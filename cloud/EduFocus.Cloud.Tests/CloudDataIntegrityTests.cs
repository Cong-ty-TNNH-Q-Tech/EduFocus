using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Api.Jobs;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Api.Push;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ContractSyncEventType = EduFocus.Cloud.Contracts.Sync.SyncEventType;
using EntitySyncEventStatus = EduFocus.Cloud.Data.Entities.SyncEventStatus;
using EntitySyncEventType = EduFocus.Cloud.Data.Entities.SyncEventType;

namespace EduFocus.Cloud.Tests;

[Collection("CloudDatabase")]
public sealed class CloudDataIntegrityTests
{
    private const string TestDbVariable = "EDUFOCUS_CLOUD_TEST_DB";
    private const string TimeZone = "Asia/Ho_Chi_Minh";

    private static readonly DateTimeOffset FixedNow = new(2026, 11, 17, 14, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly FixedToday = new(2026, 11, 17);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Orphan_cleanup_preserves_families_that_still_have_retained_session_reports_or_notifications()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);

        var familyWithReportId = Guid.NewGuid();
        var reportId = Guid.NewGuid();
        var familyWithNotificationId = Guid.NewGuid();
        var notificationId = Guid.NewGuid();
        var emptyOrphanFamilyId = Guid.NewGuid();

        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            var desktopWithReport = SeedUnclaimedFamilyGraph(db, familyWithReportId, "Report PC");
            db.SessionReports.Add(new SessionReport
            {
                Id = reportId,
                FamilyId = familyWithReportId,
                DesktopDeviceId = desktopWithReport,
                SessionId = Guid.NewGuid(),
                LocalDate = FixedToday.AddDays(-10),
                StartedAtUtc = FixedNow.AddDays(-10).AddMinutes(-45),
                EndedAtUtc = FixedNow.AddDays(-10),
                Status = EduFocus.Cloud.Data.Entities.SessionReportStatus.Completed,
                Trigger = EduFocus.Cloud.Data.Entities.SessionReportTrigger.Manual,
                TrackedSeconds = 2700,
                CreatedAtUtc = FixedNow.AddDays(-10),
                UpdatedAtUtc = FixedNow.AddDays(-10),
            });

            _ = SeedUnclaimedFamilyGraph(db, familyWithNotificationId, "Notification PC");
            db.Notifications.Add(new NotificationRecord
            {
                Id = notificationId,
                FamilyId = familyWithNotificationId,
                Category = NotificationCategory.SecurityAlert,
                DedupeKey = "security_alert:clock_jump:retained",
                LocalDate = FixedToday.AddDays(-10),
                CreatedAtUtc = FixedNow.AddDays(-10),
                SentAtUtc = FixedNow.AddDays(-10),
                Status = NotificationStatus.Sent,
            });

            _ = SeedUnclaimedFamilyGraph(db, emptyOrphanFamilyId, "Truly Empty Orphan PC");

            await db.SaveChangesAsync();
        }

        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            var maintenance = new CloudMaintenanceService(
                db,
                Options.Create(new JobOptions()),
                new PushDispatchSignal(),
                new FixedTimeProvider(FixedNow),
                NullLogger<CloudMaintenanceService>.Instance);

            var result = await maintenance.RunAsync(CancellationToken.None);
            Assert.Equal(1, result.Deleted.OrphanFamilies);
        }

        await using (var db = TestDatabase.CreateContext(connectionString))
        {
            Assert.True(await db.Families.AnyAsync(f => f.Id == familyWithReportId));
            Assert.True(await db.SessionReports.AnyAsync(r => r.Id == reportId));
            Assert.True(await db.Families.AnyAsync(f => f.Id == familyWithNotificationId));
            Assert.True(await db.Notifications.AnyAsync(n => n.Id == notificationId));
            Assert.False(await db.Families.AnyAsync(f => f.Id == emptyOrphanFamilyId));
        }
    }

    [Fact]
    public async Task Non_sync_event_unique_constraint_conflict_returns_503_instead_of_duplicate()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);
        var conflictInjector = new PreSaveConflictInjector();

        await using var factory = new CloudApiFactory(
            connectionString,
            configureServices: services =>
            {
                services.RemoveAll<DbContextOptions<CloudDbContext>>();
                services.AddDbContext<CloudDbContext>(options =>
                    options.UseSqlite(connectionString)
                        .AddInterceptors(new SqlitePragmaInterceptor(), conflictInjector));
            });

        using var anonymous = factory.CreateClient();
        var session = await CreatePairingAsync(anonymous);
        using var desktop = CreateAuthenticatedClient(factory, session.DesktopToken);

        var now = DateTimeOffset.UtcNow;
        var today = LocalToday();

        // Arm the interceptor to insert a conflicting DailySummary row on the active SQLite connection
        // right before EF Core executes CompleteEventAsync's INSERT, triggering a real SQLite Error 19
        // on UX_DailySummaries_Family_Device_Date during HTTP POST /v1/sync/events.
        conflictInjector.OnBeforeSave = async (context, trackedEntries) =>
        {
            var pendingSummary = trackedEntries
                .Select(e => e.Entity)
                .OfType<DailySummary>()
                .FirstOrDefault();
            if (pendingSummary is null)
            {
                return;
            }

            conflictInjector.OnBeforeSave = null;
            await ExecuteNonTrackedInsertAsync(
                context,
                """
                INSERT INTO "DailySummaries" (
                    "Id", "FamilyId", "DesktopDeviceId", "LocalDate",
                    "SessionsCount", "ActiveSeconds", "StudySeconds", "IdleSeconds",
                    "OnlineClassSeconds", "MonitoringEligibleSeconds", "MonitoredSeconds",
                    "FocusedSeconds", "DistractedSeconds", "AbsentSeconds", "DrowsySeconds",
                    "BlockedAttempts", "UpdatedAtUtc"
                ) VALUES ($id, $familyId, $deviceId, $localDate, 1, 1800, 1800, 0, 0, 0, 0, 0, 0, 0, 0, 0, $updatedAt);
                """,
                ("$id", Guid.NewGuid().ToString().ToUpperInvariant()),
                ("$familyId", pendingSummary.FamilyId.ToString().ToUpperInvariant()),
                ("$deviceId", pendingSummary.DesktopDeviceId.ToString().ToUpperInvariant()),
                ("$localDate", pendingSummary.LocalDate.ToString("yyyy-MM-dd")),
                ("$updatedAt", now.UtcTicks));
        };

        var summaryDto = new SyncEventDto(
            "summary-non-dup-race",
            ContractSyncEventType.DailySummary,
            now,
            JsonSerializer.SerializeToElement(new
            {
                localDate = today.ToString("yyyy-MM-dd"),
                timeZoneId = TimeZone,
                generatedAtUtc = now,
                sessionsCount = 2,
                activeSeconds = 3600,
                studySeconds = 3600,
                idleSeconds = 0,
                onlineClassSeconds = 0,
                monitoringEligibleSeconds = 3600,
                monitoredSeconds = 3600,
                focusedSeconds = 3200,
                distractedSeconds = 400,
                absentSeconds = 0,
                drowsySeconds = 0,
                blockedAttempts = 1,
                attentionPercent = 88.9,
                coveragePercent = 100.0,
            }));

        var httpResponse = await desktop.PostAsJsonAsync(
            "/v1/sync/events",
            new SyncBatchRequest([summaryDto]));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, httpResponse.StatusCode);
        var error = await httpResponse.Content.ReadFromJsonAsync<ApiErrorResponse>(Json);
        Assert.Equal("store_unavailable", error!.Error.Code);

        await using (var verifyDb = TestDatabase.CreateContext(connectionString))
        {
            // Entire transaction rolled back: neither the SyncEvent nor the injected summary remained.
            Assert.False(await verifyDb.SyncEvents.AnyAsync(e => e.ClientEventId == "summary-non-dup-race"));
            Assert.Equal(0, await verifyDb.DailySummaries.CountAsync());
        }
    }

    [Fact]
    public async Task Notification_dedupe_unique_race_still_completes_sync_event_as_applied_while_sync_event_race_returns_duplicate()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await TestDatabase.ResetAsync(connectionString);
        var conflictInjector = new PreSaveConflictInjector();

        await using var factory = new CloudApiFactory(
            connectionString,
            configureServices: services =>
            {
                services.RemoveAll<DbContextOptions<CloudDbContext>>();
                services.AddDbContext<CloudDbContext>(options =>
                    options.UseSqlite(connectionString)
                        .AddInterceptors(new SqlitePragmaInterceptor(), conflictInjector));
            });

        using var anonymous = factory.CreateClient();
        var session = await CreatePairingAsync(anonymous);

        var now = DateTimeOffset.UtcNow;
        var today = LocalToday();
        var startedAtUtc = now.AddMinutes(-7);

        // 1. Simulate a concurrent NotificationRecord race on UX_Notifications_Family_DedupeKey:
        //    SyncEvent must still succeed as Applied (notificationPlanned = false).
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
            var family = await db.Families.SingleAsync();
            var desktopDevice = await db.Devices.SingleAsync(d => d.FamilyId == family.Id);

            conflictInjector.OnBeforeSave = async (_, trackedEntries) =>
            {
                var pendingNotification = trackedEntries
                    .Select(e => e.Entity)
                    .OfType<NotificationRecord>()
                    .FirstOrDefault();
                if (pendingNotification is null)
                {
                    return;
                }

                conflictInjector.OnBeforeSave = null;
                await using var rivalDb = TestDatabase.CreateContext(connectionString);
                rivalDb.Notifications.Add(new NotificationRecord
                {
                    Id = Guid.NewGuid(),
                    FamilyId = pendingNotification.FamilyId,
                    Category = pendingNotification.Category,
                    DedupeKey = pendingNotification.DedupeKey,
                    LocalDate = pendingNotification.LocalDate,
                    CreatedAtUtc = now,
                    Status = NotificationStatus.Pending,
                });
                await rivalDb.SaveChangesAsync();
            };

            var alertDto = new SyncEventDto(
                "alert-notif-race-1",
                ContractSyncEventType.AttentionAlert,
                now,
                JsonSerializer.SerializeToElement(new
                {
                    kind = "distracted",
                    localDate = today.ToString("yyyy-MM-dd"),
                    startedAtUtc,
                    durationSeconds = 360,
                }));

            var (result, notificationPlanned) = await EduFocus.Cloud.Api.Sync.SyncEndpoints.ProcessEventAsync(
                db,
                family,
                desktopDevice.Id,
                alertDto,
                now,
                new SyncOptions(),
                new HashSet<string>(StringComparer.Ordinal),
                CancellationToken.None);

            Assert.Equal(SyncEventResultStatus.Applied, result.Status);
            Assert.False(notificationPlanned);
        }

        await using (var verifyDb = TestDatabase.CreateContext(connectionString))
        {
            var savedEvent = await verifyDb.SyncEvents.SingleAsync(e => e.ClientEventId == "alert-notif-race-1");
            Assert.Equal(EntitySyncEventStatus.Processed, savedEvent.Status);
            Assert.Equal(1, await verifyDb.Notifications.CountAsync());
        }

        // 2. Simulate a true concurrent SyncEvent race on UX_SyncEvents_Family_ClientEventId:
        //    must still return SyncEventResultStatus.Duplicate.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CloudDbContext>();
            var family = await db.Families.SingleAsync();
            var desktopDevice = await db.Devices.SingleAsync(d => d.FamilyId == family.Id);

            conflictInjector.OnBeforeSave = async (_, trackedEntries) =>
            {
                var pendingEvent = trackedEntries
                    .Select(e => e.Entity)
                    .OfType<SyncEvent>()
                    .FirstOrDefault(e => e.ClientEventId == "alert-sync-dup-race");
                if (pendingEvent is null)
                {
                    return;
                }

                conflictInjector.OnBeforeSave = null;
                await using var rivalDb = TestDatabase.CreateContext(connectionString);
                rivalDb.SyncEvents.Add(new SyncEvent
                {
                    Id = Guid.NewGuid(),
                    FamilyId = pendingEvent.FamilyId,
                    ClientEventId = pendingEvent.ClientEventId,
                    Type = EntitySyncEventType.SecurityAlert,
                    ReceivedAtUtc = now,
                    ProcessedAtUtc = now,
                    Status = EntitySyncEventStatus.Processed,
                });
                await rivalDb.SaveChangesAsync();
            };

            var dupDto = new SyncEventDto(
                "alert-sync-dup-race",
                ContractSyncEventType.SecurityAlert,
                now,
                JsonSerializer.SerializeToElement(new
                {
                    kind = "clock_jump",
                    localDate = today.ToString("yyyy-MM-dd"),
                }));

            var (dupResult, dupPlanned) = await EduFocus.Cloud.Api.Sync.SyncEndpoints.ProcessEventAsync(
                db,
                family,
                desktopDevice.Id,
                dupDto,
                now,
                new SyncOptions(),
                new HashSet<string>(StringComparer.Ordinal),
                CancellationToken.None);

            Assert.Equal(SyncEventResultStatus.Duplicate, dupResult.Status);
            Assert.False(dupPlanned);
        }
    }

    private static Guid SeedUnclaimedFamilyGraph(CloudDbContext db, Guid familyId, string desktopName)
    {
        var desktopId = Guid.NewGuid();
        db.Families.Add(new Family
        {
            Id = familyId,
            CreatedAtUtc = FixedNow.AddDays(-15),
            TimeZoneId = TimeZone,
        });
        db.Devices.Add(new Device
        {
            Id = desktopId,
            FamilyId = familyId,
            Kind = DeviceKind.Desktop,
            DisplayName = desktopName,
            Platform = "windows",
            CreatedAtUtc = FixedNow.AddDays(-15),
        });
        db.PairingSessions.Add(new PairingSession
        {
            Id = Guid.NewGuid(),
            FamilyId = familyId,
            DesktopDeviceId = desktopId,
            CodeHash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")[..32],
            CreatedAtUtc = FixedNow.AddDays(-15),
            ExpiresAtUtc = FixedNow.AddDays(-14),
        });
        return desktopId;
    }

    private static async Task<PairingSessionResponse> CreatePairingAsync(HttpClient anonymous)
    {
        var response = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows", "2.4.0", TimeZone));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PairingSessionResponse>(Json))!;
    }

    private static HttpClient CreateAuthenticatedClient(CloudApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static DateOnly LocalToday()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).DateTime);
    }

    private static async Task ExecuteNonTrackedInsertAsync(
        DbContext context,
        string sql,
        params (string Name, object Value)[] parameters)
    {
        var connection = context.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync();
        }

        await using var command = connection.CreateCommand();
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            command.Parameters.Add(parameter);
        }

        await command.ExecuteNonQueryAsync();
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class PreSaveConflictInjector : SaveChangesInterceptor
    {
        public Func<DbContext, IReadOnlyList<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry>, Task>? OnBeforeSave { get; set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (OnBeforeSave is { } callback && eventData.Context is { } context)
            {
                var entries = context.ChangeTracker
                    .Entries()
                    .Where(e => e.State == EntityState.Added)
                    .ToList();
                if (entries.Count > 0)
                {
                    await callback(context, entries);
                }
            }

            return await base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
