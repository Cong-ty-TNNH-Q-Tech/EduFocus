using EduFocus.Cloud.Api.Jobs;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Api.Push;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Tests;

[Collection("CloudDatabase")]
public sealed class MaintenanceJobTests
{
    private const string TestDbVariable = "EDUFOCUS_CLOUD_TEST_DB";
    private const string TimeZone = "Asia/Ho_Chi_Minh";

    // 2026-11-17 21:00 Asia/Ho_Chi_Minh.
    private static readonly DateTimeOffset Now = new(2026, 11, 17, 14, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 17);

    [Fact]
    public async Task Daily_summary_notification_is_created_once_per_day()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        var seeded = await SeedFamilyAsync(connectionString);
        await SeedSummaryAsync(connectionString, seeded, Today);

        await using (var db = CreateContext(connectionString))
        {
            var result = await CreateService(db).RunAsync(CancellationToken.None);
            Assert.True(result.LockAcquired);
            Assert.Equal(1, result.SummaryNotifications);

            var notification = await db.Notifications.AsNoTracking().SingleAsync();
            Assert.Equal(NotificationCategory.DailySummary, notification.Category);
            Assert.Equal("daily_summary:20261117", notification.DedupeKey);
            Assert.Equal(Today, notification.LocalDate);
            Assert.Equal(NotificationStatus.Pending, notification.Status);
        }

        await using (var db = CreateContext(connectionString))
        {
            var result = await CreateService(db).RunAsync(CancellationToken.None);
            Assert.Equal(0, result.SummaryNotifications);
            Assert.Equal(1, await db.Notifications.CountAsync());
        }
    }

    [Fact]
    public async Task Daily_summary_respects_preferences_quiet_hours_and_missing_summary()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);

        var disabled = await SeedFamilyAsync(connectionString);
        await SeedSummaryAsync(connectionString, disabled, Today);
        await SeedPreferencesAsync(connectionString, disabled.FamilyId, prefs => prefs.DailySummary = false);

        var quiet = await SeedFamilyAsync(connectionString);
        await SeedSummaryAsync(connectionString, quiet, Today);
        await SeedPreferencesAsync(connectionString, quiet.FamilyId, prefs =>
        {
            prefs.QuietStartMinutes = 20 * 60;
            prefs.QuietEndMinutes = 23 * 60;
        });

        var missingSummary = await SeedFamilyAsync(connectionString);
        await SeedPreferencesAsync(connectionString, missingSummary.FamilyId, _ => { });

        var atThreshold = await SeedFamilyAsync(connectionString);
        await SeedSummaryAsync(connectionString, atThreshold, Today);
        await SeedPreferencesAsync(connectionString, atThreshold.FamilyId, prefs =>
            prefs.DailySummaryMinutes = 21 * 60);

        await using var db = CreateContext(connectionString);
        var result = await CreateService(db).RunAsync(CancellationToken.None);

        Assert.Equal(1, result.SummaryNotifications);
        var notification = await db.Notifications.AsNoTracking().SingleAsync();
        Assert.Equal(atThreshold.FamilyId, notification.FamilyId);
    }

    [Fact]
    public async Task Daily_summary_during_overnight_quiet_hours_is_created_once_quiet_hours_end()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        var family = await SeedFamilyAsync(connectionString);
        await SeedSummaryAsync(connectionString, family, Today);
        await SeedPreferencesAsync(connectionString, family.FamilyId, prefs =>
        {
            prefs.QuietStartMinutes = 22 * 60;
            prefs.QuietEndMinutes = 6 * 60;
            prefs.DailySummaryMinutes = 23 * 60;
        });

        // 23:15 local on Today (inside quiet hours): suppressed for now.
        var duringQuiet = new DateTimeOffset(2026, 11, 17, 16, 15, 0, TimeSpan.Zero);
        await using (var db = CreateContext(connectionString))
        {
            var result = await CreateService(db, duringQuiet).RunAsync(CancellationToken.None);
            Assert.Equal(0, result.SummaryNotifications);
        }

        // 06:05 local on Today + 1 (quiet hours ended): yesterday's summary is created once.
        var afterQuiet = new DateTimeOffset(2026, 11, 17, 23, 5, 0, TimeSpan.Zero);
        await using (var db = CreateContext(connectionString))
        {
            var result = await CreateService(db, afterQuiet).RunAsync(CancellationToken.None);
            Assert.Equal(1, result.SummaryNotifications);
            var notification = await db.Notifications.AsNoTracking().SingleAsync();
            Assert.Equal("daily_summary:20261117", notification.DedupeKey);
            Assert.Equal(Today, notification.LocalDate);
        }

        // Running again does not duplicate.
        await using (var db = CreateContext(connectionString))
        {
            var result = await CreateService(db, afterQuiet.AddMinutes(5)).RunAsync(CancellationToken.None);
            Assert.Equal(0, result.SummaryNotifications);
        }
    }

    [Fact]
    public async Task Retention_removes_only_expired_rows()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        var seeded = await SeedFamilyAsync(connectionString);

        Guid expiredPairingId;
        Guid keptPairingId;
        Guid expiredSyncId;
        Guid keptSyncId;
        Guid expiredNotificationId;
        Guid keptNotificationId;
        Guid expiredSummaryId;
        Guid keptSummaryId;
        Guid expiredAuditId;
        Guid keptAuditId;
        Guid expiredFamilyId;
        Guid keptFamilyId;

        await using (var db = CreateContext(connectionString))
        {
            expiredPairingId = Guid.NewGuid();
            keptPairingId = Guid.NewGuid();
            db.PairingSessions.AddRange(
                NewPairing(expiredPairingId, seeded, Now.AddHours(-25)),
                NewPairing(keptPairingId, seeded, Now.AddHours(-1)));

            expiredSyncId = Guid.NewGuid();
            keptSyncId = Guid.NewGuid();
            db.SyncEvents.AddRange(
                NewSyncEvent(expiredSyncId, seeded.FamilyId, "sync-old", Now.AddDays(-8)),
                NewSyncEvent(keptSyncId, seeded.FamilyId, "sync-new", Now.AddDays(-6)));

            expiredNotificationId = Guid.NewGuid();
            keptNotificationId = Guid.NewGuid();
            db.Notifications.AddRange(
                NewNotification(expiredNotificationId, seeded.FamilyId, "notify-old", Now.AddDays(-31)),
                NewNotification(keptNotificationId, seeded.FamilyId, "notify-new", Now.AddDays(-29)));

            expiredSummaryId = Guid.NewGuid();
            keptSummaryId = Guid.NewGuid();
            db.DailySummaries.AddRange(
                NewSummary(expiredSummaryId, seeded, new DateOnly(2026, 5, 20), Now.AddDays(-181)),
                NewSummary(keptSummaryId, seeded, new DateOnly(2026, 5, 22), Now.AddDays(-179)));

            expiredAuditId = Guid.NewGuid();
            keptAuditId = Guid.NewGuid();
            db.CloudAuditLogs.AddRange(
                NewAudit(expiredAuditId, Now.AddDays(-366)),
                NewAudit(keptAuditId, Now.AddDays(-364)));

            expiredFamilyId = Guid.NewGuid();
            keptFamilyId = Guid.NewGuid();
            db.Families.AddRange(
                new Family
                {
                    Id = expiredFamilyId,
                    CreatedAtUtc = Now.AddDays(-60),
                    TimeZoneId = TimeZone,
                    DeletedAtUtc = Now.AddDays(-31),
                },
                new Family
                {
                    Id = keptFamilyId,
                    CreatedAtUtc = Now.AddDays(-60),
                    TimeZoneId = TimeZone,
                    DeletedAtUtc = Now.AddDays(-1),
                });

            await db.SaveChangesAsync();
        }

        await using (var db = CreateContext(connectionString))
        {
            var result = await CreateService(db).RunAsync(CancellationToken.None);
            Assert.Equal(new RetentionCounts(1, 1, 1, 1, 1, 1), result.Deleted);
            Assert.Equal(6, result.Deleted.Total);
        }

        await using (var db = CreateContext(connectionString))
        {
            Assert.False(await db.PairingSessions.AnyAsync(x => x.Id == expiredPairingId));
            Assert.True(await db.PairingSessions.AnyAsync(x => x.Id == keptPairingId));
            Assert.False(await db.SyncEvents.AnyAsync(x => x.Id == expiredSyncId));
            Assert.True(await db.SyncEvents.AnyAsync(x => x.Id == keptSyncId));
            Assert.False(await db.Notifications.AnyAsync(x => x.Id == expiredNotificationId));
            Assert.True(await db.Notifications.AnyAsync(x => x.Id == keptNotificationId));
            Assert.False(await db.DailySummaries.AnyAsync(x => x.Id == expiredSummaryId));
            Assert.True(await db.DailySummaries.AnyAsync(x => x.Id == keptSummaryId));
            Assert.False(await db.CloudAuditLogs.AnyAsync(x => x.Id == expiredAuditId));
            Assert.True(await db.CloudAuditLogs.AnyAsync(x => x.Id == keptAuditId));
            Assert.False(await db.Families.AnyAsync(x => x.Id == expiredFamilyId));
            Assert.True(await db.Families.AnyAsync(x => x.Id == keptFamilyId));
        }
    }

    [Fact]
    public async Task Session_report_retention_uses_server_receipt_time()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        var seeded = await SeedFamilyAsync(connectionString);

        var lateId = Guid.NewGuid();
        var expiredId = Guid.NewGuid();
        await using (var db = CreateContext(connectionString))
        {
            db.SessionReports.AddRange(
                NewSessionReport(lateId, seeded, Now, Now.AddDays(-40)),
                NewSessionReport(expiredId, seeded, Now.AddDays(-31), Now.AddDays(-1)));
            await db.SaveChangesAsync();
        }

        await using (var db = CreateContext(connectionString))
        {
            var result = await CreateService(db).RunAsync(CancellationToken.None);
            Assert.Equal(1, result.Deleted.SessionReports);
        }

        await using (var db = CreateContext(connectionString))
        {
            Assert.True(await db.SessionReports.AnyAsync(r => r.Id == lateId));
            Assert.False(await db.SessionReports.AnyAsync(r => r.Id == expiredId));
        }
    }

    [Fact]
    public async Task Retention_removes_orphan_unclaimed_families_revoked_tokens_and_invalidated_push_registrations()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        var active = await SeedFamilyAsync(connectionString);
        await SeedSummaryAsync(connectionString, active, Today);

        var orphanFamilyId = Guid.NewGuid();
        var orphanDesktopId = Guid.NewGuid();
        var revokedTokenId = Guid.NewGuid();
        var invalidatedPushId = Guid.NewGuid();

        await using (var db = CreateContext(connectionString))
        {
            db.Families.Add(new Family
            {
                Id = orphanFamilyId,
                CreatedAtUtc = Now.AddHours(-48),
                TimeZoneId = TimeZone,
            });
            db.Devices.Add(new Device
            {
                Id = orphanDesktopId,
                FamilyId = orphanFamilyId,
                Kind = DeviceKind.Desktop,
                DisplayName = "Orphan PC",
                Platform = "windows",
                CreatedAtUtc = Now.AddHours(-48),
            });
            db.PairingSessions.Add(new PairingSession
            {
                Id = Guid.NewGuid(),
                FamilyId = orphanFamilyId,
                DesktopDeviceId = orphanDesktopId,
                CodeHash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")[..32],
                CreatedAtUtc = Now.AddHours(-48),
                ExpiresAtUtc = Now.AddHours(-25),
            });

            var mobileId = Guid.NewGuid();
            db.Devices.Add(new Device
            {
                Id = mobileId,
                FamilyId = active.FamilyId,
                Kind = DeviceKind.Mobile,
                DisplayName = "Parent Phone",
                Platform = "android",
                CreatedAtUtc = Now.AddDays(-40),
            });
            db.DeviceTokens.Add(new DeviceToken
            {
                Id = revokedTokenId,
                DeviceId = active.DesktopDeviceId,
                TokenHash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")[..32],
                Scopes = "sync",
                CreatedAtUtc = Now.AddDays(-40),
                RevokedAtUtc = Now.AddDays(-31),
            });
            db.PushRegistrations.Add(new PushRegistration
            {
                Id = invalidatedPushId,
                DeviceId = mobileId,
                Endpoint = "https://push.example.com/sub/old",
                P256dh = "BAne4XPEmYu3KTOfxo4SXY2xZ3fRLQQ6QANsm9tBChPE2BifuZZqNZJIGf_kWIzIeGXB95zCJvAHNjR3-sOVZaw",
                Auth = "AAAAAAAAAAAAAAAAAAAAAA",
                Platform = "android",
                UpdatedAtUtc = Now.AddDays(-40),
                InvalidatedAtUtc = Now.AddDays(-31),
            });

            await db.SaveChangesAsync();
        }

        await using (var db = CreateContext(connectionString))
        {
            var result = await CreateService(db).RunAsync(CancellationToken.None);
            Assert.Equal(1, result.Deleted.OrphanFamilies);
            Assert.Equal(1, result.Deleted.RevokedTokens);
            Assert.Equal(1, result.Deleted.InvalidatedPushRegistrations);
        }

        await using (var db = CreateContext(connectionString))
        {
            Assert.False(await db.Families.AnyAsync(f => f.Id == orphanFamilyId));
            Assert.True(await db.Families.AnyAsync(f => f.Id == active.FamilyId));
            Assert.False(await db.DeviceTokens.AnyAsync(t => t.Id == revokedTokenId));
            Assert.False(await db.PushRegistrations.AnyAsync(p => p.Id == invalidatedPushId));
        }
    }

    private static CloudMaintenanceService CreateService(CloudDbContext db, DateTimeOffset? now = null) =>
        new(
            db,
            Options.Create(new JobOptions()),
            new PushDispatchSignal(),
            new FixedTimeProvider(now ?? Now),
            NullLogger<CloudMaintenanceService>.Instance);

    private static PairingSession NewPairing(
        Guid id,
        SeededFamily seeded,
        DateTimeOffset expiresAtUtc) =>
        new()
        {
            Id = id,
            FamilyId = seeded.FamilyId,
            DesktopDeviceId = seeded.DesktopDeviceId,
            CodeHash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")[..32],
            CreatedAtUtc = expiresAtUtc.AddHours(-1),
            ExpiresAtUtc = expiresAtUtc,
        };

    private static SyncEvent NewSyncEvent(
        Guid id,
        Guid familyId,
        string clientEventId,
        DateTimeOffset receivedAtUtc) =>
        new()
        {
            Id = id,
            FamilyId = familyId,
            ClientEventId = clientEventId,
            Type = SyncEventType.SecurityAlert,
            ReceivedAtUtc = receivedAtUtc,
            Status = SyncEventStatus.Processed,
            ProcessedAtUtc = receivedAtUtc,
        };

    private static NotificationRecord NewNotification(
        Guid id,
        Guid familyId,
        string dedupeKey,
        DateTimeOffset createdAtUtc) =>
        new()
        {
            Id = id,
            FamilyId = familyId,
            Category = NotificationCategory.SecurityAlert,
            DedupeKey = dedupeKey,
            CreatedAtUtc = createdAtUtc,
            SentAtUtc = createdAtUtc,
            Status = NotificationStatus.Sent,
        };

    private static SessionReport NewSessionReport(
        Guid id,
        SeededFamily seeded,
        DateTimeOffset createdAtUtc,
        DateTimeOffset updatedAtUtc) =>
        new()
        {
            Id = id,
            FamilyId = seeded.FamilyId,
            DesktopDeviceId = seeded.DesktopDeviceId,
            SessionId = Guid.NewGuid(),
            LocalDate = Today,
            StartedAtUtc = Now.AddMinutes(-30),
            EndedAtUtc = Now,
            Status = SessionReportStatus.Completed,
            Trigger = SessionReportTrigger.Manual,
            TrackedSeconds = 1800,
            CreatedAtUtc = createdAtUtc,
            UpdatedAtUtc = updatedAtUtc,
        };

    private static DailySummary NewSummary(
        Guid id,
        SeededFamily seeded,
        DateOnly localDate,
        DateTimeOffset updatedAtUtc) =>
        new()
        {
            Id = id,
            FamilyId = seeded.FamilyId,
            DesktopDeviceId = seeded.DesktopDeviceId,
            LocalDate = localDate,
            SessionsCount = 1,
            ActiveSeconds = 3600,
            StudySeconds = 3600,
            MonitoringEligibleSeconds = 3600,
            MonitoredSeconds = 3600,
            FocusedSeconds = 3000,
            UpdatedAtUtc = updatedAtUtc,
        };

    private static CloudAuditLog NewAudit(Guid id, DateTimeOffset createdAtUtc) =>
        new()
        {
            Id = id,
            Action = "TestAudit",
            MetadataJson = "{}",
            CreatedAtUtc = createdAtUtc,
        };

    private static async Task<SeededFamily> SeedFamilyAsync(string connectionString)
    {
        var familyId = Guid.NewGuid();
        var desktopDeviceId = Guid.NewGuid();
        await using var db = CreateContext(connectionString);
        db.Families.Add(new Family
        {
            Id = familyId,
            CreatedAtUtc = Now.AddDays(-30),
            TimeZoneId = TimeZone,
        });
        db.Devices.Add(new Device
        {
            Id = desktopDeviceId,
            FamilyId = familyId,
            Kind = DeviceKind.Desktop,
            DisplayName = "Student PC",
            Platform = "windows",
            CreatedAtUtc = Now.AddDays(-30),
        });
        await db.SaveChangesAsync();
        return new SeededFamily(familyId, desktopDeviceId);
    }

    private static async Task SeedPreferencesAsync(
        string connectionString,
        Guid familyId,
        Action<NotificationPreference> configure)
    {
        await using var db = CreateContext(connectionString);
        var preferences = new NotificationPreference
        {
            FamilyId = familyId,
            TimeZoneId = TimeZone,
            UpdatedAtUtc = Now,
        };
        configure(preferences);
        db.NotificationPreferences.Add(preferences);
        await db.SaveChangesAsync();
    }

    private static async Task SeedSummaryAsync(
        string connectionString,
        SeededFamily seeded,
        DateOnly localDate)
    {
        await using var db = CreateContext(connectionString);
        db.DailySummaries.Add(NewSummary(Guid.NewGuid(), seeded, localDate, Now));
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Retention_prunes_abandoned_pending_payments_keeps_paid_records_and_sweeps_in_memory_rate_limiters()
    {
        var tempDbPath = Path.Combine(Path.GetTempPath(), $"edufocus-maint-210-{Guid.NewGuid():N}.db");
        var connStr = $"Data Source={tempDbPath};Pooling=False";
        try
        {
            var familyId = Guid.NewGuid();
            var expiredPendingId = Guid.NewGuid();
            var recentPendingId = Guid.NewGuid();
            var oldPaidId = Guid.NewGuid();

            await using (var setupDb = CreateContext(connStr))
            {
                await setupDb.Database.MigrateAsync();
                setupDb.Families.Add(new Family
                {
                    Id = familyId,
                    CreatedAtUtc = Now.AddDays(-60),
                    TimeZoneId = TimeZone,
                });
                setupDb.PaymentTransactions.AddRange(
                    new PaymentTransaction
                    {
                        Id = expiredPendingId,
                        FamilyId = familyId,
                        Provider = PaymentProviderKind.PayOs,
                        OrderCode = 910001,
                        PlanCode = "pro_monthly",
                        AmountVnd = 49_000,
                        Status = PaymentTransactionStatus.Pending,
                        CreatedAtUtc = Now.AddDays(-10),
                        ExpiresAtUtc = Now.AddDays(-9),
                    },
                    new PaymentTransaction
                    {
                        Id = recentPendingId,
                        FamilyId = familyId,
                        Provider = PaymentProviderKind.PayOs,
                        OrderCode = 910002,
                        PlanCode = "pro_monthly",
                        AmountVnd = 49_000,
                        Status = PaymentTransactionStatus.Pending,
                        CreatedAtUtc = Now.AddHours(-1),
                        ExpiresAtUtc = Now.AddMinutes(-30),
                    },
                    new PaymentTransaction
                    {
                        Id = oldPaidId,
                        FamilyId = familyId,
                        Provider = PaymentProviderKind.PayOs,
                        OrderCode = 910003,
                        PlanCode = "pro_monthly",
                        AmountVnd = 49_000,
                        Status = PaymentTransactionStatus.Paid,
                        CreatedAtUtc = Now.AddDays(-40),
                        PaidAtUtc = Now.AddDays(-40),
                        ExpiresAtUtc = Now.AddDays(-40),
                    });
                await setupDb.SaveChangesAsync();
            }

            var clock = new FixedTimeProvider(Now.AddDays(-2));
            var snapshotLimiter = new EduFocus.Cloud.Api.Snapshots.SnapshotRateLimiter();
            var voucherLimiter = new EduFocus.Cloud.Api.Billing.VoucherRedeemAttemptLimiter(clock);

            var autoSweptFamilyId = Guid.NewGuid();
            var maintenanceSweptFamilyId = Guid.NewGuid();
            var activeFamilyId = Guid.NewGuid();
            var staleDeviceId = Guid.NewGuid();
            var revokedDeviceId = Guid.NewGuid();

            _ = snapshotLimiter.TryAcquireOrReject(new Microsoft.AspNetCore.Http.DefaultHttpContext(), autoSweptFamilyId, "pro_monthly", Now.AddDays(-2));
            Assert.Equal(1, snapshotLimiter.TrackedFamilyCount);

            // Advancing > 10m triggers automatic MaybeSweep, evicting autoSweptFamilyId (> 24h old) immediately.
            _ = snapshotLimiter.TryAcquireOrReject(new Microsoft.AspNetCore.Http.DefaultHttpContext(), maintenanceSweptFamilyId, "pro_monthly", Now.AddHours(-23).AddMinutes(-50));
            _ = snapshotLimiter.TryAcquireOrReject(new Microsoft.AspNetCore.Http.DefaultHttpContext(), activeFamilyId, "pro_monthly", Now.AddMinutes(-5));

            voucherLimiter.RecordFailure(staleDeviceId);
            voucherLimiter.RecordFailure(revokedDeviceId);
            voucherLimiter.RemoveDevice(revokedDeviceId);

            Assert.Equal(2, snapshotLimiter.TrackedFamilyCount);
            Assert.Equal(1, voucherLimiter.TrackedDeviceCount);

            await using (var runDb = CreateContext(connStr))
            {
                var service = new CloudMaintenanceService(
                    runDb,
                    Options.Create(new JobOptions()),
                    new PushDispatchSignal(),
                    new FixedTimeProvider(Now.AddHours(1)),
                    NullLogger<CloudMaintenanceService>.Instance,
                    snapshotLimiter,
                    voucherLimiter);

                var result = await service.RunAsync(CancellationToken.None);
                Assert.True(result.LockAcquired);
                Assert.Equal(1, result.Deleted.ExpiredPendingPayments);
            }

            Assert.Equal(1, snapshotLimiter.TrackedFamilyCount);
            Assert.Equal(0, voucherLimiter.TrackedDeviceCount);

            snapshotLimiter.RemoveFamily(activeFamilyId);
            Assert.Equal(0, snapshotLimiter.TrackedFamilyCount);

            await using (var verifyDb = CreateContext(connStr))
            {
                Assert.False(await verifyDb.PaymentTransactions.AnyAsync(t => t.Id == expiredPendingId));
                Assert.True(await verifyDb.PaymentTransactions.AnyAsync(t => t.Id == recentPendingId));
                Assert.True(await verifyDb.PaymentTransactions.AnyAsync(t => t.Id == oldPaidId));
            }
        }
        finally
        {
            try
            {
                if (File.Exists(tempDbPath))
                    File.Delete(tempDbPath);
            }
            catch
            {
            }
        }
    }

    private static string? TestConnectionString() =>
        Environment.GetEnvironmentVariable(TestDbVariable) is { Length: > 0 } value
            ? value
            : null;

    private static Task ResetDatabaseAsync(string connectionString) =>
        TestDatabase.ResetAsync(connectionString);

    private static CloudDbContext CreateContext(string connectionString) =>
            new(new DbContextOptionsBuilder<CloudDbContext>().UseSqlite(connectionString).Options);

    private sealed record SeededFamily(Guid FamilyId, Guid DesktopDeviceId);

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
