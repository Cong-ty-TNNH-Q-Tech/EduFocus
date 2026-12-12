using System.Data.Common;
using System.Text.Json;
using EduFocus.Cloud.Api.Auth;
using EduFocus.Cloud.Api.Common;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Api.Push;
using EduFocus.Cloud.Api.RateLimiting;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ContractEventType = EduFocus.Cloud.Contracts.Sync.SyncEventType;
using ContractReportStatus = EduFocus.Cloud.Contracts.Sync.SessionReportStatus;
using ContractReportTrigger = EduFocus.Cloud.Contracts.Sync.SessionReportTrigger;
using ContractStateSource = EduFocus.Cloud.Contracts.Sync.ProtectionStateSource;
using EntityEventType = EduFocus.Cloud.Data.Entities.SyncEventType;
using EntityStateSource = EduFocus.Cloud.Data.Entities.ProtectionStateSource;

namespace EduFocus.Cloud.Api.Sync;

public static class SyncEndpoints
{
    public static IEndpointRouteBuilder MapSyncEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/sync/events", IngestAsync)
            .RequireAuthorization(AuthorizationPolicies.Sync)
            .RequireRateLimiting(RateLimitPolicies.Sync);

        return endpoints;
    }

    private static async Task<IResult> IngestAsync(
        HttpContext httpContext,
        CloudDbContext db,
        IOptions<SyncOptions> syncOptions,
        PushDispatchSignal dispatchSignal,
        CancellationToken cancellationToken)
    {
        var options = syncOptions.Value;
        var sizeFeature = httpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (sizeFeature is { IsReadOnly: false })
        {
            sizeFeature.MaxRequestBodySize = options.MaxBodyBytes;
        }

        if (httpContext.Request.ContentLength > options.MaxBodyBytes)
        {
            return PayloadTooLarge(options.MaxBodyBytes);
        }

        if (!httpContext.Request.HasJsonContentType())
        {
            return ApiResults.Error(
                StatusCodes.Status415UnsupportedMediaType,
                "unsupported_media_type",
                "Định dạng nội dung không được hỗ trợ.");
        }

        RawSyncBatchRequest? batch;
        try
        {
            batch = await httpContext.Request.ReadFromJsonAsync<RawSyncBatchRequest>(
                ApiJson.Options, cancellationToken);
        }
        catch (Exception exception) when (exception is JsonException or BadHttpRequestException)
        {
            return ApiResults.InvalidRequest("Body không đúng định dạng JSON.");
        }

        if (batch?.Events is null || batch.Events.Count == 0)
        {
            return ApiResults.InvalidRequest("Batch phải có ít nhất một sự kiện.");
        }

        if (batch.Events.Count > options.MaxEventsPerBatch)
        {
            return ApiResults.Error(
                StatusCodes.Status400BadRequest,
                "too_many_events",
                $"Batch tối đa {options.MaxEventsPerBatch} sự kiện.");
        }

        var familyId = httpContext.User.FamilyId();
        var deviceId = httpContext.User.DeviceId();
        var family = await db.Families
            .FirstOrDefaultAsync(f => f.Id == familyId, cancellationToken);
        if (family is null || family.DeletedAtUtc is not null)
        {
            return ApiResults.NotFound();
        }

        var now = DateTimeOffset.UtcNow;
        var results = new List<SyncEventResult>(batch.Events.Count);
        var notificationsPlanned = 0;

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var candidateIds = batch.Events
                .Where(e => e is not null)
                .Select(e => e!.ClientEventId?.Trim())
                .Where(id => !string.IsNullOrWhiteSpace(id)
                    && id.Length <= SyncPayloadValidator.MaxClientEventIdLength
                    && !id.Any(char.IsControl))
                .Select(id => id!)
                .Distinct(StringComparer.Ordinal)
                .ToList();

            var knownDuplicates = candidateIds.Count == 0
                ? new HashSet<string>(StringComparer.Ordinal)
                : (await db.SyncEvents
                    .AsNoTracking()
                    .Where(e => e.FamilyId == family.Id && candidateIds.Contains(e.ClientEventId))
                    .Select(e => e.ClientEventId)
                    .ToListAsync(cancellationToken))
                    .ToHashSet(StringComparer.Ordinal);

            foreach (var rawEvent in batch.Events)
            {
                if (rawEvent is null)
                {
                    results.Add(new SyncEventResult(
                        string.Empty,
                        SyncEventResultStatus.Rejected,
                        "invalid_event",
                        "Sự kiện không hợp lệ."));
                    continue;
                }

                // Parse the type out of the raw element so an unknown enum is rejected
                // per event instead of failing deserialization for the whole batch.
                if (!TryParseEventType(rawEvent.Type, out var eventType))
                {
                    results.Add(new SyncEventResult(
                        rawEvent.ClientEventId?.Trim() ?? string.Empty,
                        SyncEventResultStatus.Rejected,
                        "invalid_event",
                        "Loại sự kiện không hợp lệ."));
                    continue;
                }

                var dto = new SyncEventDto(
                    rawEvent.ClientEventId ?? string.Empty,
                    eventType,
                    rawEvent.OccurredAtUtc,
                    rawEvent.Payload);
                var (result, notificationPlanned) = await ProcessEventAsync(
                    db, family, deviceId, dto, now, options, knownDuplicates, cancellationToken);
                if (notificationPlanned)
                {
                    notificationsPlanned++;
                }

                results.Add(result);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return StoreUnavailable();
        }
        catch (DbException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return StoreUnavailable();
        }

        if (notificationsPlanned > 0)
        {
            dispatchSignal.Notify();
        }

        return Results.Ok(new SyncBatchResponse(results, now));
    }

    public static async Task<(SyncEventResult Result, bool NotificationPlanned)> ProcessEventAsync(
        CloudDbContext db,
        Family family,
        Guid deviceId,
        SyncEventDto dto,
        DateTimeOffset now,
        SyncOptions options,
        HashSet<string> knownDuplicates,
        CancellationToken cancellationToken)
    {
        var validation = SyncPayloadValidator.Validate(dto, now);
        var clientEventId = dto.ClientEventId?.Trim() ?? string.Empty;
        var storableId = !string.IsNullOrWhiteSpace(clientEventId)
            && clientEventId.Length <= SyncPayloadValidator.MaxClientEventIdLength
            && !clientEventId.Any(char.IsControl);

        if (storableId && knownDuplicates.Contains(clientEventId))
        {
            return (
                new SyncEventResult(clientEventId, SyncEventResultStatus.Duplicate),
                false);
        }

        var baselineEntries = db.ChangeTracker.Entries().Select(e => e.Entity).ToHashSet();

        SyncEvent? entity = null;
        if (storableId && TryMapType(dto.Type, out var entityType))
        {
            entity = new SyncEvent
            {
                Id = Guid.NewGuid(),
                FamilyId = family.Id,
                ClientEventId = clientEventId,
                Type = entityType,
                ReceivedAtUtc = now,
                Status = SyncEventStatus.Pending,
            };
            db.SyncEvents.Add(entity);
        }

        try
        {
            if (!validation.IsValid)
            {
                await CompleteEventAsync(db, entity, SyncEventStatus.Rejected, now, cancellationToken);
                if (storableId)
                    knownDuplicates.Add(clientEventId);

                return (
                    new SyncEventResult(
                        clientEventId,
                        SyncEventResultStatus.Rejected,
                        validation.Code,
                        validation.Message),
                    false);
            }

            var apply = await ApplyAsync(
                db, family, deviceId, validation.Value!, now, options, cancellationToken);
            if (apply.Code is not null)
            {
                await CompleteEventAsync(db, entity, SyncEventStatus.Rejected, now, cancellationToken);
                if (storableId)
                    knownDuplicates.Add(clientEventId);

                return (
                    new SyncEventResult(
                        clientEventId,
                        SyncEventResultStatus.Rejected,
                        apply.Code,
                        apply.Message),
                    false);
            }

            await CompleteEventAsync(db, entity, SyncEventStatus.Processed, now, cancellationToken);
            if (storableId)
                knownDuplicates.Add(clientEventId);

            var planned = PlanNotification(validation.Value!, clientEventId, apply.ReferenceId);
            var notificationPlanned = await TryPersistNotificationAsync(
                db, family.Id, planned, now, cancellationToken);

            return (
                new SyncEventResult(clientEventId, SyncEventResultStatus.Applied),
                notificationPlanned);
        }
        catch (DbUpdateException ex) when (storableId && IsSyncEventDuplicateConflict(ex))
        {
            foreach (var entry in db.ChangeTracker.Entries().ToList())
            {
                if (!baselineEntries.Contains(entry.Entity))
                {
                    entry.State = EntityState.Detached;
                }
                else if (entry.State == EntityState.Modified)
                {
                    await entry.ReloadAsync(cancellationToken);
                }
            }

            knownDuplicates.Add(clientEventId);
            return (
                new SyncEventResult(clientEventId, SyncEventResultStatus.Duplicate),
                false);
        }
    }

    private static bool IsSyncEventDuplicateConflict(DbUpdateException exception)
    {
        var message = exception.InnerException?.Message ?? exception.Message;
        return message.Contains("UNIQUE constraint failed: SyncEvents.FamilyId, SyncEvents.ClientEventId", StringComparison.OrdinalIgnoreCase)
            || message.Contains("UX_SyncEvents_Family_ClientEventId", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsNotificationDedupeConflict(DbUpdateException exception)
    {
        var message = exception.InnerException?.Message ?? exception.Message;
        return message.Contains("UNIQUE constraint failed: Notifications.FamilyId, Notifications.DedupeKey", StringComparison.OrdinalIgnoreCase)
            || message.Contains("UX_Notifications_Family_DedupeKey", StringComparison.OrdinalIgnoreCase);
    }

    private static PlannedNotification? PlanNotification(
        ValidatedSyncEvent validated,
        string clientEventId,
        Guid? reportReferenceId) =>
        validated.Type switch
        {
            ContractEventType.DailySummary => null,
            ContractEventType.ProtectionState => null,
            ContractEventType.SessionActivityReport when reportReferenceId is { } referenceId
                && (validated.SessionActivityReport!.Apps.Count > 0
                    || validated.SessionActivityReport.Websites.Count > 0) =>
                NotificationPlanner.SessionReport(
                    validated.SessionActivityReport.LocalDate,
                    validated.SessionActivityReport.SessionId,
                    referenceId),
            ContractEventType.SessionActivityReport => null,
            _ => NotificationPlanner.ForAlert(validated, clientEventId),
        };

    private static async Task<bool> TryPersistNotificationAsync(
        CloudDbContext db,
        Guid familyId,
        PlannedNotification? planned,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (planned is null)
        {
            return false;
        }

        var exists = db.Notifications.Local.Any(
                n => n.FamilyId == familyId && n.DedupeKey == planned.DedupeKey)
            || await db.Notifications
                .AsNoTracking()
                .AnyAsync(
                    n => n.FamilyId == familyId && n.DedupeKey == planned.DedupeKey,
                    cancellationToken);
        if (exists)
        {
            return false;
        }

        var record = new NotificationRecord
        {
            Id = Guid.NewGuid(),
            FamilyId = familyId,
            Category = planned.Category,
            DedupeKey = planned.DedupeKey,
            ReferenceId = planned.ReferenceId,
            Reason = planned.Reason,
            LocalDate = planned.LocalDate,
            CreatedAtUtc = now,
            Status = NotificationStatus.Pending,
        };
        db.Notifications.Add(record);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (IsNotificationDedupeConflict(ex))
        {
            db.Entry(record).State = EntityState.Detached;
            return false;
        }
    }

    private static async Task CompleteEventAsync(
        CloudDbContext db,
        SyncEvent? entity,
        SyncEventStatus status,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (entity is not null)
        {
            entity.Status = status;
            entity.ProcessedAtUtc = now;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task<ApplyResult> ApplyAsync(
        CloudDbContext db,
        Family family,
        Guid deviceId,
        ValidatedSyncEvent validated,
        DateTimeOffset now,
        SyncOptions options,
        CancellationToken cancellationToken) =>
        validated.Type switch
        {
            ContractEventType.DailySummary => await ApplyDailySummaryAsync(
                db, family, deviceId, validated.DailySummary!, now, options, cancellationToken),
            ContractEventType.SessionActivityReport => await ApplySessionReportAsync(
                db, family, deviceId, validated.SessionActivityReport!, now, cancellationToken),
            ContractEventType.ProtectionState => await ApplyProtectionStateAsync(
                db, family, deviceId, validated.ProtectionState!, now, cancellationToken),
            _ => ApplyResult.Ok,
        };

    private static async Task<ApplyResult> ApplyDailySummaryAsync(
        CloudDbContext db,
        Family family,
        Guid deviceId,
        DailySummaryPayload payload,
        DateTimeOffset now,
        SyncOptions options,
        CancellationToken cancellationToken)
    {
        var timeZoneId = payload.TimeZoneId ?? family.TimeZoneId;
        var timeZone = TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone)
            ? zone
            : TimeZoneInfo.Utc;
        var todayLocal = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, timeZone).DateTime);
        var oldestLocalDate = todayLocal.AddDays(1 - options.DailySummaryWindowDays);

        if (payload.LocalDate < oldestLocalDate)
        {
            return ApplyResult.Rejected("stale_summary", "Bản tóm tắt đã quá cũ.");
        }

        if (payload.LocalDate > todayLocal)
        {
            return ApplyResult.Rejected("invalid_payload", "Ngày tóm tắt không hợp lệ.");
        }

        var summary = await db.DailySummaries
            .FirstOrDefaultAsync(
                s => s.FamilyId == family.Id
                    && s.DesktopDeviceId == deviceId
                    && s.LocalDate == payload.LocalDate,
                cancellationToken);

        if (summary is not null && summary.UpdatedAtUtc >= payload.GeneratedAtUtc)
        {
            return ApplyResult.Ok;
        }

        if (payload.TimeZoneId is { } newTimeZoneId && newTimeZoneId != family.TimeZoneId)
        {
            var previousTimeZoneId = family.TimeZoneId;
            family.TimeZoneId = newTimeZoneId;

            var preferences = await db.NotificationPreferences
                .FirstOrDefaultAsync(p => p.FamilyId == family.Id, cancellationToken);
            if (preferences is not null && preferences.UpdatedAtUtc < payload.GeneratedAtUtc)
            {
                preferences.TimeZoneId = newTimeZoneId;
                preferences.UpdatedAtUtc = now;
            }

            db.CloudAuditLogs.Add(CloudAudit.Create(
                family.Id,
                deviceId,
                "FamilyTimeZoneChanged",
                now,
                new { oldTimeZoneId = previousTimeZoneId, newTimeZoneId }));
        }

        if (summary is null)
        {
            summary = new DailySummary
            {
                Id = Guid.NewGuid(),
                FamilyId = family.Id,
                DesktopDeviceId = deviceId,
                LocalDate = payload.LocalDate,
            };
            db.DailySummaries.Add(summary);
        }

        summary.SessionsCount = payload.SessionsCount;
        summary.ActiveSeconds = payload.ActiveSeconds;
        summary.StudySeconds = payload.StudySeconds;
        summary.IdleSeconds = payload.IdleSeconds;
        summary.OnlineClassSeconds = payload.OnlineClassSeconds;
        summary.MonitoringEligibleSeconds = payload.MonitoringEligibleSeconds;
        summary.MonitoredSeconds = payload.MonitoredSeconds;
        summary.FocusedSeconds = payload.FocusedSeconds;
        summary.DistractedSeconds = payload.DistractedSeconds;
        summary.AbsentSeconds = payload.AbsentSeconds;
        summary.DrowsySeconds = payload.DrowsySeconds;
        summary.YawnCount = payload.YawnCount;
        summary.GazeDistractedSeconds = payload.GazeDistractedSeconds;
        summary.BlockedAttempts = payload.BlockedAttempts;
        summary.AttentionPercent = payload.AttentionPercent;
        summary.CoveragePercent = payload.CoveragePercent;
        summary.UpdatedAtUtc = payload.GeneratedAtUtc;
        return ApplyResult.Ok;
    }

    private static async Task<ApplyResult> ApplySessionReportAsync(
        CloudDbContext db,
        Family family,
        Guid deviceId,
        SessionActivityReportPayload payload,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var report = await db.SessionReports
            .FirstOrDefaultAsync(
                r => r.FamilyId == family.Id
                    && r.DesktopDeviceId == deviceId
                    && r.SessionId == payload.SessionId,
                cancellationToken);

        // An older payload for an already stored report must not trigger a
        // fresh notification with stale in-memory values.
        if (report is not null && report.UpdatedAtUtc >= payload.EndedAtUtc)
            return ApplyResult.Ok;

        if (report is null)
        {
            report = new SessionReport
            {
                Id = Guid.NewGuid(),
                FamilyId = family.Id,
                DesktopDeviceId = deviceId,
                SessionId = payload.SessionId,
                CreatedAtUtc = now,
            };
            db.SessionReports.Add(report);
        }
        else
        {
            var previous = await db.SessionReportActivities
                .Where(a => a.SessionReportId == report.Id)
                .ToListAsync(cancellationToken);
            db.SessionReportActivities.RemoveRange(previous);
        }

        report.LocalDate = payload.LocalDate;
        report.StartedAtUtc = payload.StartedAtUtc;
        report.EndedAtUtc = payload.EndedAtUtc;
        report.Status = payload.Status switch
        {
            ContractReportStatus.Completed => EduFocus.Cloud.Data.Entities.SessionReportStatus.Completed,
            ContractReportStatus.Aborted => EduFocus.Cloud.Data.Entities.SessionReportStatus.Aborted,
            _ => EduFocus.Cloud.Data.Entities.SessionReportStatus.Interrupted,
        };
        report.Trigger = payload.Trigger switch
        {
            ContractReportTrigger.Manual => EduFocus.Cloud.Data.Entities.SessionReportTrigger.Manual,
            ContractReportTrigger.Schedule => EduFocus.Cloud.Data.Entities.SessionReportTrigger.Schedule,
            _ => EduFocus.Cloud.Data.Entities.SessionReportTrigger.Recovery,
        };
        report.TrackedSeconds = payload.TrackedSeconds;
        report.YawnCount = payload.YawnCount;
        report.DrowsySeconds = payload.DrowsySeconds;
        report.GazeDistractedSeconds = payload.GazeDistractedSeconds;
        report.AppsTruncated = payload.AppsTruncated;
        report.WebsitesTruncated = payload.WebsitesTruncated;
        report.UpdatedAtUtc = payload.EndedAtUtc;

        AddActivities(db, report.Id, SessionActivityKind.App, payload.Apps);
        AddActivities(db, report.Id, SessionActivityKind.Website, payload.Websites);

        return ApplyResult.OkWithReference(report.Id);
    }

    private static async Task<ApplyResult> ApplyProtectionStateAsync(
        CloudDbContext db,
        Family family,
        Guid deviceId,
        ProtectionStatePayload payload,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var state = await db.DeviceProtectionStates
            .FirstOrDefaultAsync(
                s => s.FamilyId == family.Id && s.DeviceId == deviceId,
                cancellationToken);

        if (state is not null && state.ChangedAtUtc > payload.ChangedAtUtc)
        {
            return ApplyResult.Ok;
        }

        if (state is null)
        {
            state = new DeviceProtectionState
            {
                FamilyId = family.Id,
                DeviceId = deviceId,
            };
            db.DeviceProtectionStates.Add(state);
        }

        state.Enabled = payload.Enabled;
        state.Source = payload.Source switch
        {
            ContractStateSource.Manual => EntityStateSource.Manual,
            ContractStateSource.Schedule => EntityStateSource.Schedule,
            ContractStateSource.Remote => EntityStateSource.Remote,
            _ => EntityStateSource.None,
        };
        state.ScheduleOverrideUntilUtc = payload.ScheduleOverrideUntilUtc;
        state.ChangedAtUtc = payload.ChangedAtUtc;
        state.UpdatedAtUtc = now;

        return ApplyResult.Ok;
    }

    private static void AddActivities(
        CloudDbContext db,
        Guid reportId,
        SessionActivityKind kind,
        IReadOnlyList<SessionActivityItemDto> items)
    {
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            db.SessionReportActivities.Add(new SessionReportActivity
            {
                Id = Guid.NewGuid(),
                SessionReportId = reportId,
                Kind = kind,
                Name = item.Name.Trim(),
                Seconds = item.Seconds,
                Ordinal = index,
            });
        }
    }

    private static bool TryParseEventType(JsonElement element, out ContractEventType type)
    {
        type = default;
        if (element.ValueKind is not (JsonValueKind.String or JsonValueKind.Number))
        {
            return false;
        }

        try
        {
            type = element.Deserialize<ContractEventType>(ApiJson.Options);
        }
        catch (JsonException)
        {
            return false;
        }

        return Enum.IsDefined(type);
    }

    private static bool TryMapType(ContractEventType type, out EntityEventType mapped)
    {
        switch (type)
        {
            case ContractEventType.DailySummary:
                mapped = EntityEventType.DailySummary;
                return true;
            case ContractEventType.AttentionAlert:
                mapped = EntityEventType.AttentionAlert;
                return true;
            case ContractEventType.ProtectionOff:
                mapped = EntityEventType.ProtectionOff;
                return true;
            case ContractEventType.SecurityAlert:
                mapped = EntityEventType.SecurityAlert;
                return true;
            case ContractEventType.BlockedAttempt:
                mapped = EntityEventType.BlockedAttempt;
                return true;
            case ContractEventType.ActivityEvent:
                mapped = EntityEventType.ActivityEvent;
                return true;
            case ContractEventType.SessionActivityReport:
                mapped = EntityEventType.SessionActivityReport;
                return true;
            case ContractEventType.ProtectionState:
                mapped = EntityEventType.ProtectionState;
                return true;
            default:
                mapped = default;
                return false;
        }
    }

    private static IResult PayloadTooLarge(int maxBodyBytes) =>
        ApiResults.Error(
            StatusCodes.Status413PayloadTooLarge,
            "payload_too_large",
            $"Batch vượt quá giới hạn {maxBodyBytes / 1024} KB.");

    private static IResult StoreUnavailable() =>
        ApiResults.Error(
            StatusCodes.Status503ServiceUnavailable,
            "store_unavailable",
            "Không lưu được sự kiện, vui lòng thử lại.");

    private readonly record struct ApplyResult(string? Code, string? Message, Guid? ReferenceId)
    {
        public static ApplyResult Ok => new(null, null, null);

        public static ApplyResult OkWithReference(Guid referenceId) => new(null, null, referenceId);

        public static ApplyResult Rejected(string code, string message) => new(code, message, null);
    }
}

internal sealed record RawSyncBatchRequest(IReadOnlyList<RawSyncEventDto?>? Events);

internal sealed record RawSyncEventDto(
    string? ClientEventId,
    JsonElement Type,
    DateTimeOffset OccurredAtUtc,
    JsonElement Payload);
