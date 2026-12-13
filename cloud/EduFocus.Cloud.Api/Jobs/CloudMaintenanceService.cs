using EduFocus.Cloud.Api.Billing;
using EduFocus.Cloud.Api.Commands;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Api.Push;
using EduFocus.Cloud.Api.Snapshots;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Api.Jobs;

public sealed record RetentionCounts(
    int PairingSessions,
    int SyncEvents,
    int Notifications,
    int DailySummaries,
    int CloudAuditLogs,
    int SoftDeletedFamilies,
    int RevokedTokens = 0,
    int InvalidatedPushRegistrations = 0,
    int OrphanFamilies = 0,
    int SessionReports = 0,
    int Commands = 0,
    int EncryptedSnapshots = 0,
    int ExpiredPendingPayments = 0)
{
    public int Total =>
        PairingSessions
        + SyncEvents
        + Notifications
        + DailySummaries
        + CloudAuditLogs
        + SoftDeletedFamilies
        + RevokedTokens
        + InvalidatedPushRegistrations
        + OrphanFamilies
        + SessionReports
        + Commands
        + EncryptedSnapshots
        + ExpiredPendingPayments;
}

public sealed record MaintenanceResult(
    bool LockAcquired,
    int SummaryNotifications,
    RetentionCounts Deleted)
{
    public static MaintenanceResult Skipped { get; } =
        new(false, 0, new RetentionCounts(0, 0, 0, 0, 0, 0));
}

public sealed class CloudMaintenanceService(
    CloudDbContext db,
    IOptions<JobOptions> options,
    PushDispatchSignal dispatchSignal,
    TimeProvider timeProvider,
    ILogger<CloudMaintenanceService> logger,
    SnapshotRateLimiter? snapshotRateLimiter = null,
    VoucherRedeemAttemptLimiter? voucherAttemptLimiter = null)
{
    private const int BatchParameterChunkSize = 400;

    public async Task<MaintenanceResult> RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        await ExpireOverdueCommandsAsync(now, cancellationToken);
        var summaryNotifications = await CreateDailySummaryNotificationsAsync(now, cancellationToken);
        var deleted = await ApplyRetentionAsync(now, cancellationToken);

        logger.LogInformation(
            "Cloud maintenance finished: {SummaryNotifications} summary notifications queued, " +
            "{DeletedTotal} expired rows deleted.",
            summaryNotifications,
            deleted.Total);
        return new MaintenanceResult(true, summaryNotifications, deleted);
    }

    private async Task<int> CreateDailySummaryNotificationsAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // Batch query 1: load active families joined with notification preferences in a single query (#178).
        var familyRows = await (
                from family in db.Families.AsNoTracking()
                where family.DeletedAtUtc == null
                join pref in db.NotificationPreferences.AsNoTracking()
                    on family.Id equals pref.FamilyId into prefGroup
                from pref in prefGroup.DefaultIfEmpty()
                select new
                {
                    FamilyId = family.Id,
                    FamilyTimeZoneId = family.TimeZoneId,
                    HasPreferences = pref != null,
                    DailySummaryEnabled = pref == null || pref.DailySummary,
                    PrefTimeZoneId = pref != null ? pref.TimeZoneId : null,
                    DailySummaryMinutes = pref != null ? pref.DailySummaryMinutes : 20 * 60 + 30,
                    QuietStartMinutes = pref != null ? pref.QuietStartMinutes : 22 * 60,
                    QuietEndMinutes = pref != null ? pref.QuietEndMinutes : 6 * 60,
                })
            .ToListAsync(cancellationToken);

        if (familyRows.Count == 0)
        {
            return 0;
        }

        var candidates = new List<(Guid FamilyId, DateOnly LocalDate, string DedupeKey)>(familyRows.Count * 2);
        foreach (var row in familyRows)
        {
            if (row.HasPreferences && !row.DailySummaryEnabled)
            {
                continue;
            }

            var timeZoneId = row.PrefTimeZoneId ?? row.FamilyTimeZoneId;
            if (PushRules.IsQuietHours(now, timeZoneId, row.QuietStartMinutes, row.QuietEndMinutes))
            {
                continue;
            }

            var zone = TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var found)
                ? found
                : TimeZoneInfo.Utc;
            var localNow = TimeZoneInfo.ConvertTime(now, zone);
            var localMinutes = (localNow.Hour * 60) + localNow.Minute;
            var localDate = DateOnly.FromDateTime(localNow.DateTime);

            // Catch up yesterday's summary if its scheduled time fell inside overnight quiet hours.
            var yesterday = localDate.AddDays(-1);
            candidates.Add((row.FamilyId, yesterday, NotificationPlanner.DailySummary(yesterday).DedupeKey));

            if (localMinutes >= row.DailySummaryMinutes)
            {
                candidates.Add((row.FamilyId, localDate, NotificationPlanner.DailySummary(localDate).DedupeKey));
            }
        }

        if (candidates.Count == 0)
        {
            return 0;
        }

        // Batch query 2: resolve which (FamilyId, LocalDate) pairs actually have DailySummaries.
        var minDate = candidates.Min(c => c.LocalDate);
        var maxDate = candidates.Max(c => c.LocalDate);
        var distinctFamilyIds = candidates.Select(c => c.FamilyId).Distinct().ToList();
        var availableSummaries = new HashSet<(Guid FamilyId, DateOnly LocalDate)>();

        foreach (var familyChunk in distinctFamilyIds.Chunk(BatchParameterChunkSize))
        {
            var rows = await db.DailySummaries
                .AsNoTracking()
                .Where(s => s.LocalDate >= minDate
                    && s.LocalDate <= maxDate
                    && familyChunk.Contains(s.FamilyId))
                .Select(s => new { s.FamilyId, s.LocalDate })
                .Distinct()
                .ToListAsync(cancellationToken);
            foreach (var item in rows)
            {
                availableSummaries.Add((item.FamilyId, item.LocalDate));
            }
        }

        var eligible = candidates
            .Where(c => availableSummaries.Contains((c.FamilyId, c.LocalDate)))
            .ToList();
        if (eligible.Count == 0)
        {
            return 0;
        }

        // Batch query 3: resolve which (FamilyId, DedupeKey) notifications already exist.
        var dedupeKeys = eligible.Select(c => c.DedupeKey).Distinct(StringComparer.Ordinal).ToArray();
        var eligibleFamilyIds = eligible.Select(c => c.FamilyId).Distinct().ToList();
        var existingNotifications = new HashSet<(Guid FamilyId, string DedupeKey)>();

        foreach (var familyChunk in eligibleFamilyIds.Chunk(BatchParameterChunkSize))
        {
            var rows = await db.Notifications
                .AsNoTracking()
                .Where(n => familyChunk.Contains(n.FamilyId) && dedupeKeys.Contains(n.DedupeKey))
                .Select(n => new { n.FamilyId, n.DedupeKey })
                .ToListAsync(cancellationToken);
            foreach (var item in rows)
            {
                existingNotifications.Add((item.FamilyId, item.DedupeKey));
            }
        }

        var created = 0;
        foreach (var candidate in eligible)
        {
            if (!existingNotifications.Add((candidate.FamilyId, candidate.DedupeKey)))
            {
                continue;
            }

            db.Notifications.Add(new NotificationRecord
            {
                Id = Guid.NewGuid(),
                FamilyId = candidate.FamilyId,
                Category = NotificationCategory.DailySummary,
                DedupeKey = candidate.DedupeKey,
                LocalDate = candidate.LocalDate,
                CreatedAtUtc = now,
                Status = NotificationStatus.Pending,
            });
            created++;
        }

        if (created == 0)
        {
            return 0;
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Concurrent maintenance invocation hit UX_Notifications_Family_DedupeKey;
            // fall back safely without crashing the worker.
            db.ChangeTracker.Clear();
            return 0;
        }

        dispatchSignal.Notify();
        return created;
    }

    private async Task<RetentionCounts> ApplyRetentionAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var pairingCutoff = now.AddHours(-settings.PairingSessionHours);
        var notificationCutoff = now.AddDays(-settings.NotificationDays);

        await EduFocus.Cloud.Api.Billing.SchoolSeatReleaseHelper.SeatMutationGate.WaitAsync(cancellationToken);
        try
        {
            await using var transaction = db.Database.CurrentTransaction is null
                ? await db.BeginImmediateTransactionAsync(cancellationToken)
                : null;

        var orphanFamilies = await db.Families
            .Where(f => f.DeletedAtUtc == null
                && f.CreatedAtUtc < pairingCutoff
                && !db.Devices.Any(d => d.FamilyId == f.Id && d.Kind == DeviceKind.Mobile)
                && !db.SyncEvents.Any(e => e.FamilyId == f.Id)
                && !db.DailySummaries.Any(s => s.FamilyId == f.Id)
                && !db.SessionReports.Any(r => r.FamilyId == f.Id)
                && !db.Notifications.Any(n => n.FamilyId == f.Id)
                && !db.Commands.Any(c => c.FamilyId == f.Id)
                && !db.DeviceProtectionStates.Any(s => s.FamilyId == f.Id)
                && db.PairingSessions.Any(s => s.FamilyId == f.Id && s.ClaimedAtUtc == null && s.ExpiresAtUtc < pairingCutoff)
                && !db.PairingSessions.Any(s => s.FamilyId == f.Id && (s.ClaimedAtUtc != null || s.ExpiresAtUtc >= pairingCutoff)))
            .ExecuteDeleteAsync(cancellationToken);

        var pairingSessions = await db.PairingSessions
            .Where(s => s.ExpiresAtUtc < pairingCutoff)
            .ExecuteDeleteAsync(cancellationToken);
        var syncEvents = await db.SyncEvents
            .Where(e => e.ReceivedAtUtc < now.AddDays(-settings.SyncEventDays))
            .ExecuteDeleteAsync(cancellationToken);
        var notifications = await db.Notifications
            .Where(n => n.CreatedAtUtc < notificationCutoff)
            .ExecuteDeleteAsync(cancellationToken);
        var sessionReports = await db.SessionReports
            .Where(r => r.CreatedAtUtc < now.AddDays(-settings.SessionReportDays))
            .ExecuteDeleteAsync(cancellationToken);
        var commands = await db.Commands
            .Where(c => c.CreatedAtUtc < now.AddDays(-settings.CommandDays))
            .ExecuteDeleteAsync(cancellationToken);
        var dailySummaries = await db.DailySummaries
            .Where(s => s.UpdatedAtUtc < now.AddDays(-settings.DailySummaryDays))
            .ExecuteDeleteAsync(cancellationToken);
        var auditLogs = await db.CloudAuditLogs
            .Where(a => a.CreatedAtUtc < now.AddDays(-settings.CloudAuditDays)
                && a.Action != EduFocus.Cloud.Api.Billing.FamilyEntitlementEvaluator.PairingInstallationAnchorAction
                && a.Action != EduFocus.Cloud.Api.Billing.FamilyEntitlementEvaluator.TrialInheritedAnchorAction)
            .ExecuteDeleteAsync(cancellationToken);
        var softDeletedCutoff = now.AddDays(-settings.SoftDeletedFamilyDays);
        var softDeletedFamilyIds = await db.Families
            .AsNoTracking()
            .Where(f => f.DeletedAtUtc != null && f.DeletedAtUtc < softDeletedCutoff)
            .Select(f => f.Id)
            .ToListAsync(cancellationToken);
        if (softDeletedFamilyIds.Count > 0)
        {
            await EduFocus.Cloud.Api.Billing.SchoolSeatReleaseHelper.ReleaseForFamiliesAsync(
                db,
                softDeletedFamilyIds,
                now,
                cancellationToken: cancellationToken);
        }

        var families = await db.Families
            .Where(f => f.DeletedAtUtc != null
                && f.DeletedAtUtc < softDeletedCutoff)
            .ExecuteDeleteAsync(cancellationToken);
        var revokedTokens = await db.DeviceTokens
            .Where(t => t.RevokedAtUtc != null && t.RevokedAtUtc < notificationCutoff)
            .ExecuteDeleteAsync(cancellationToken);
        var invalidatedPushRegistrations = await db.PushRegistrations
            .Where(p => p.InvalidatedAtUtc != null && p.InvalidatedAtUtc < notificationCutoff)
            .ExecuteDeleteAsync(cancellationToken);
        var expiredSnapshots = await db.EncryptedSnapshots
            .Where(s => s.ExpiresAtUtc <= now)
            .ExecuteDeleteAsync(cancellationToken);
        var pendingPaymentCutoff = now.AddDays(-Math.Max(1, settings.PendingPaymentDays));
        var expiredPendingPayments = await db.PaymentTransactions
            .Where(t => t.Status == PaymentTransactionStatus.Pending && t.ExpiresAtUtc < pendingPaymentCutoff)
            .ExecuteDeleteAsync(cancellationToken);

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            if (snapshotRateLimiter is not null)
            {
                foreach (var deletedFamilyId in softDeletedFamilyIds)
                {
                    snapshotRateLimiter.RemoveFamily(deletedFamilyId);
                }

                snapshotRateLimiter.SweepExpired(now);
            }

            voucherAttemptLimiter?.SweepExpired(now);

            return new RetentionCounts(
                pairingSessions,
                syncEvents,
                notifications,
                dailySummaries,
                auditLogs,
                families,
                revokedTokens,
                invalidatedPushRegistrations,
                orphanFamilies,
                sessionReports,
                commands,
                expiredSnapshots,
                expiredPendingPayments);
        }
        finally
        {
            EduFocus.Cloud.Api.Billing.SchoolSeatReleaseHelper.SeatMutationGate.Release();
        }
    }

    private async Task ExpireOverdueCommandsAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var graceCutoff = now - CommandEndpoints.SnapshotPayloadResultGrace;
        var overdue = await db.Commands
            .AsNoTracking()
            .Where(c => (c.Status == RemoteCommandStatus.Pending
                    || c.Status == RemoteCommandStatus.Delivered)
                && c.ExpiresAtUtc <= now
                && (c.Kind != RemoteCommandKind.CaptureSnapshot
                    || c.PayloadReadyAtUtc == null
                    || c.PayloadReadyAtUtc <= graceCutoff))
            .ToListAsync(cancellationToken);
        if (overdue.Count == 0)
        {
            return;
        }

        var anyExpired = false;
        foreach (var command in overdue)
        {
            if (await CommandEndpoints.TryExpireCommandAtomicallyAsync(db, command, now, cancellationToken))
            {
                anyExpired = true;
            }
        }

        if (anyExpired)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
