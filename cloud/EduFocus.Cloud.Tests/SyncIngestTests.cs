using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using EntitySyncEventStatus = EduFocus.Cloud.Data.Entities.SyncEventStatus;
using SyncEventType = EduFocus.Cloud.Contracts.Sync.SyncEventType;
using EntityReportStatus = EduFocus.Cloud.Data.Entities.SessionReportStatus;
using EntityReportTrigger = EduFocus.Cloud.Data.Entities.SessionReportTrigger;

namespace EduFocus.Cloud.Tests;

[Collection("CloudDatabase")]
public sealed class SyncIngestTests
{
    private const string TestDbVariable = "EDUFOCUS_CLOUD_TEST_DB";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Ingest_is_idempotent_and_upserts_daily_summary()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();
        var desktopToken = await CreateDesktopTokenAsync(anonymous);
        using var desktop = CreateAuthenticatedClient(factory, desktopToken);

        var today = LocalToday();
        var generatedAtUtc = DateTimeOffset.UtcNow;
        var summaryEvent = new SyncEventDto(
            "summary-1",
            SyncEventType.DailySummary,
            generatedAtUtc,
            SummaryPayload(today, generatedAtUtc, studySeconds: 3600));
        var alertEvent = new SyncEventDto(
            "alert-1",
            SyncEventType.AttentionAlert,
            generatedAtUtc,
            JsonSerializer.SerializeToElement(new
            {
                kind = "distracted",
                localDate = today.ToString("yyyy-MM-dd"),
                startedAtUtc = generatedAtUtc.AddMinutes(-6),
                durationSeconds = 360,
            }));

        var first = await PostBatchAsync(desktop, summaryEvent, alertEvent);
        Assert.Equal(SyncEventResultStatus.Applied, first[0].Status);
        Assert.Equal(SyncEventResultStatus.Applied, first[1].Status);

        await using (var db = CreateContext(connectionString))
        {
            var summary = await db.DailySummaries.AsNoTracking().SingleAsync();
            Assert.Equal(3600, summary.StudySeconds);
            Assert.Equal(85.7, summary.AttentionPercent);

            var events = await db.SyncEvents.AsNoTracking().ToListAsync();
            Assert.Equal(2, events.Count);
            Assert.All(events, e => Assert.Equal(EntitySyncEventStatus.Processed, e.Status));

            var notification = await db.Notifications.AsNoTracking().SingleAsync();
            Assert.Equal(NotificationCategory.AttentionAlert, notification.Category);
            Assert.Equal(NotificationStatus.Pending, notification.Status);
            Assert.Equal(today, notification.LocalDate);
            Assert.StartsWith("attention_alert:distracted:", notification.DedupeKey);
        }

        var repeat = await PostBatchAsync(desktop, summaryEvent, alertEvent);
        Assert.All(repeat, result => Assert.Equal(SyncEventResultStatus.Duplicate, result.Status));
        await using (var db = CreateContext(connectionString))
        {
            Assert.Equal(1, await db.Notifications.CountAsync());
        }

        var newerGeneratedAt = generatedAtUtc.AddMinutes(5);
        var newer = await PostBatchAsync(desktop, new SyncEventDto(
            "summary-2",
            SyncEventType.DailySummary,
            newerGeneratedAt,
            SummaryPayload(today, newerGeneratedAt, studySeconds: 7200)));
        Assert.Equal(SyncEventResultStatus.Applied, newer[0].Status);

        var olderGeneratedAt = generatedAtUtc.AddMinutes(1);
        var older = await PostBatchAsync(desktop, new SyncEventDto(
            "summary-3",
            SyncEventType.DailySummary,
            olderGeneratedAt,
            SummaryPayload(today, olderGeneratedAt, studySeconds: 1800)));
        Assert.Equal(SyncEventResultStatus.Applied, older[0].Status);

        var stale = await PostBatchAsync(desktop, new SyncEventDto(
            "summary-stale",
            SyncEventType.DailySummary,
            generatedAtUtc,
            SummaryPayload(today.AddDays(-8), generatedAtUtc, studySeconds: 900)));
        Assert.Equal(SyncEventResultStatus.Rejected, stale[0].Status);
        Assert.Equal("stale_summary", stale[0].Code);

        await using (var db = CreateContext(connectionString))
        {
            var summary = await db.DailySummaries.AsNoTracking().SingleAsync();
            Assert.Equal(7200, summary.StudySeconds);
            Assert.Equal(5, await db.SyncEvents.CountAsync());
        }
    }

    [Fact]
    public async Task Batch_limits_and_payload_whitelist_are_enforced()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();
        var desktopToken = await CreateDesktopTokenAsync(anonymous);
        using var desktop = CreateAuthenticatedClient(factory, desktopToken);

        var today = LocalToday().ToString("yyyy-MM-dd");
        var now = DateTimeOffset.UtcNow;

        var tooMany = new SyncBatchRequest(Enumerable.Range(0, 51)
            .Select(i => new SyncEventDto(
                $"alert-{i}",
                SyncEventType.SecurityAlert,
                now,
                JsonSerializer.SerializeToElement(new { kind = "clock_jump", localDate = today })))
            .ToList());
        var tooManyResponse = await desktop.PostAsJsonAsync("/v1/sync/events", tooMany);
        Assert.Equal(HttpStatusCode.BadRequest, tooManyResponse.StatusCode);
        var tooManyBody = await tooManyResponse.Content.ReadFromJsonAsync<EduFocus.Cloud.Contracts.Common.ApiErrorResponse>(Json);
        Assert.Equal("too_many_events", tooManyBody!.Error.Code);

        var exactlyFifty = new SyncBatchRequest(Enumerable.Range(0, 50)
            .Select(i => new SyncEventDto(
                $"alert-{i}",
                SyncEventType.SecurityAlert,
                now,
                JsonSerializer.SerializeToElement(new { kind = "clock_jump", localDate = today })))
            .ToList());
        var fiftyResponse = await desktop.PostAsJsonAsync("/v1/sync/events", exactlyFifty);
        Assert.Equal(HttpStatusCode.OK, fiftyResponse.StatusCode);

        var unknownField = await PostBatchAsync(desktop, new SyncEventDto(
            "unknown-field-1",
            SyncEventType.ProtectionOff,
            now,
            JsonSerializer.SerializeToElement(new
            {
                source = "parent",
                localDate = today,
                url = "https://secret.example.com",
                windowTitle = "Math homework",
            })));
        Assert.Equal(SyncEventResultStatus.Rejected, unknownField[0].Status);
        Assert.Equal("unknown_field", unknownField[0].Code);

        await using (var db = CreateContext(connectionString))
        {
            var rejected = await db.SyncEvents.AsNoTracking()
                .SingleAsync(e => e.ClientEventId == "unknown-field-1");
            Assert.Equal(EntitySyncEventStatus.Rejected, rejected.Status);
            Assert.Equal(50, await db.SyncEvents.CountAsync(e => e.ClientEventId.StartsWith("alert-")));
        }

        var oversizedPayload = JsonSerializer.SerializeToElement(new
        {
            source = "parent",
            localDate = today,
            padding = new string('a', 70_000),
        });
        var oversizedResponse = await desktop.PostAsJsonAsync(
            "/v1/sync/events",
            new SyncBatchRequest([
                new SyncEventDto("big-1", SyncEventType.ProtectionOff, now, oversizedPayload),
            ]));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, oversizedResponse.StatusCode);
        var oversizedError = await oversizedResponse.Content.ReadFromJsonAsync<EduFocus.Cloud.Contracts.Common.ApiErrorResponse>(Json);
        Assert.Equal("payload_too_large", oversizedError!.Error.Code);
    }

    [Fact]
    public async Task Invalid_enums_and_out_of_window_dates_are_rejected_per_event()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();
        var desktopToken = await CreateDesktopTokenAsync(anonymous);
        using var desktop = CreateAuthenticatedClient(factory, desktopToken);

        var now = DateTimeOffset.UtcNow;
        var today = LocalToday();
        var todayText = today.ToString("yyyy-MM-dd");
        var body = new
        {
            events = new object[]
            {
                new { clientEventId = "bad-type-number", type = 99, occurredAtUtc = now, payload = new { } },
                new { clientEventId = "bad-type-string", type = "bogus", occurredAtUtc = now, payload = new { } },
                new
                {
                    clientEventId = "bad-kind",
                    type = "attention_alert",
                    occurredAtUtc = now,
                    payload = new { kind = 99, localDate = todayText, startedAtUtc = now, durationSeconds = 300 },
                },
                new
                {
                    clientEventId = "future-summary",
                    type = "daily_summary",
                    occurredAtUtc = now,
                    payload = new { localDate = todayText, generatedAtUtc = now.AddDays(1) },
                },
                new
                {
                    clientEventId = "old-alert",
                    type = "security_alert",
                    occurredAtUtc = now,
                    payload = new
                    {
                        kind = "clock_jump",
                        localDate = today.AddDays(-30).ToString("yyyy-MM-dd"),
                    },
                },
                new
                {
                    clientEventId = "good-alert",
                    type = "security_alert",
                    occurredAtUtc = now,
                    payload = new { kind = "clock_jump", localDate = todayText },
                },
            },
        };

        var response = await desktop.PostAsJsonAsync("/v1/sync/events", body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<SyncBatchResponse>(Json);
        Assert.NotNull(payload);
        var results = payload.Results.ToDictionary(result => result.ClientEventId);

        foreach (var id in new[] { "bad-type-number", "bad-type-string" })
        {
            Assert.Equal(SyncEventResultStatus.Rejected, results[id].Status);
            Assert.Equal("invalid_event", results[id].Code);
        }

        foreach (var id in new[] { "bad-kind", "future-summary", "old-alert" })
        {
            Assert.Equal(SyncEventResultStatus.Rejected, results[id].Status);
            Assert.Equal("invalid_payload", results[id].Code);
        }

        Assert.Equal(SyncEventResultStatus.Applied, results["good-alert"].Status);

        await using var db = CreateContext(connectionString);
        Assert.Equal(4, await db.SyncEvents.CountAsync());
        Assert.Equal(3, await db.SyncEvents.CountAsync(e => e.Status == EntitySyncEventStatus.Rejected));
        Assert.Equal(1, await db.SyncEvents.CountAsync(e => e.Status == EntitySyncEventStatus.Processed));
        Assert.Equal(0, await db.DailySummaries.CountAsync());
        var notification = await db.Notifications.AsNoTracking().SingleAsync();
        Assert.Equal(NotificationCategory.SecurityAlert, notification.Category);
    }

    [Fact]
    public async Task Blocked_attempt_events_queue_one_notification_each()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();
        var desktopToken = await CreateDesktopTokenAsync(anonymous);
        using var desktop = CreateAuthenticatedClient(factory, desktopToken);

        var today = LocalToday().ToString("yyyy-MM-dd");
        var now = DateTimeOffset.UtcNow;
        var payload = JsonSerializer.SerializeToElement(new { localDate = today });

        var first = await PostBatchAsync(desktop, new SyncEventDto(
            "blocked-1",
            SyncEventType.BlockedAttempt,
            now,
            payload));
        Assert.Equal(SyncEventResultStatus.Applied, first[0].Status);

        var second = await PostBatchAsync(desktop, new SyncEventDto(
            "blocked-2",
            SyncEventType.BlockedAttempt,
            now,
            payload));
        Assert.Equal(SyncEventResultStatus.Applied, second[0].Status);

        await using var db = CreateContext(connectionString);
        var notifications = await db.Notifications.AsNoTracking().ToListAsync();
        Assert.Equal(2, notifications.Count);
        Assert.All(notifications, notification =>
        {
            Assert.Equal(NotificationCategory.BlockedAttempt, notification.Category);
            Assert.Equal(NotificationStatus.Pending, notification.Status);
            Assert.StartsWith("blocked_attempt:", notification.DedupeKey);
        });
        Assert.Equal(2, notifications.Select(n => n.DedupeKey).Distinct().Count());
    }

    [Fact]
    public async Task Activity_events_coalesce_and_session_reports_upsert()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();
        var desktopToken = await CreateDesktopTokenAsync(anonymous);
        using var desktop = CreateAuthenticatedClient(factory, desktopToken);

        var today = LocalToday();
        var todayText = today.ToString("yyyy-MM-dd");
        var now = DateTimeOffset.UtcNow;
        var minute = new DateTimeOffset(
            now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, TimeSpan.Zero);
        var sessionId = Guid.NewGuid();

        var activities = await PostBatchAsync(
            desktop,
            new SyncEventDto(
                "activity-1",
                SyncEventType.ActivityEvent,
                now,
                JsonSerializer.SerializeToElement(new
                {
                    sessionId,
                    localDate = todayText,
                    kind = "website",
                    name = "youtube.com",
                    category = "distraction",
                    observedAtUtc = minute,
                })),
            new SyncEventDto(
                "activity-2",
                SyncEventType.ActivityEvent,
                now,
                JsonSerializer.SerializeToElement(new
                {
                    sessionId,
                    localDate = todayText,
                    kind = "app",
                    name = "Code.exe",
                    category = "study",
                    observedAtUtc = minute.AddSeconds(10),
                })));

        Assert.All(activities, result => Assert.Equal(SyncEventResultStatus.Applied, result.Status));

        await using (var db = CreateContext(connectionString))
        {
            var notification = await db.Notifications.AsNoTracking().SingleAsync();
            Assert.Equal(NotificationCategory.ActivityAlert, notification.Category);
            Assert.Equal(NotificationStatus.Pending, notification.Status);
            Assert.StartsWith("activity_alert:", notification.DedupeKey);
        }

        var startedAtUtc = now.AddMinutes(-10);
        var endedAtUtc = now;
        var report = await PostBatchAsync(desktop, new SyncEventDto(
            "report-1",
            SyncEventType.SessionActivityReport,
            now,
            ReportPayload(sessionId, todayText, startedAtUtc, endedAtUtc)));
        Assert.Equal(SyncEventResultStatus.Applied, report[0].Status);

        Guid reportId;
        await using (var db = CreateContext(connectionString))
        {
            var stored = await db.SessionReports
                .AsNoTracking()
                .SingleAsync(r => r.SessionId == sessionId);
            reportId = stored.Id;
            Assert.Equal(EntityReportStatus.Completed, stored.Status);
            Assert.Equal(EntityReportTrigger.Manual, stored.Trigger);
            Assert.Equal(600, stored.TrackedSeconds);

            var reportNotification = await db.Notifications.AsNoTracking()
                .SingleAsync(n => n.Category == NotificationCategory.SessionActivityReport);
            Assert.Equal(reportId, reportNotification.ReferenceId);
            Assert.StartsWith($"session_report:{sessionId:N}", reportNotification.DedupeKey);

            var items = await db.SessionReportActivities.AsNoTracking()
                .Where(a => a.SessionReportId == reportId)
                .OrderBy(a => a.Kind)
                .ThenBy(a => a.Ordinal)
                .ToListAsync();
            Assert.Equal(2, items.Count);
            Assert.Contains(items, item =>
                item.Kind == SessionActivityKind.Website && item.Name == "youtube.com");
            Assert.Contains(items, item =>
                item.Kind == SessionActivityKind.App && item.Name == "Code.exe");
        }

        var emptySessionId = Guid.NewGuid();
        var empty = await PostBatchAsync(desktop, new SyncEventDto(
            "report-empty",
            SyncEventType.SessionActivityReport,
            now,
            ReportPayload(
                emptySessionId,
                todayText,
                startedAtUtc,
                endedAtUtc,
                apps: [],
                websites: [])));
        Assert.Equal(SyncEventResultStatus.Applied, empty[0].Status);

        var updated = await PostBatchAsync(desktop, new SyncEventDto(
            "report-1-updated",
            SyncEventType.SessionActivityReport,
            now,
            ReportPayload(
                sessionId,
                todayText,
                startedAtUtc,
                endedAtUtc.AddMinutes(1),
                apps: [new { name = "Code.exe", seconds = 500 }],
                websites: [])));
        Assert.Equal(SyncEventResultStatus.Applied, updated[0].Status);

        await using (var db = CreateContext(connectionString))
        {
            Assert.Equal(2, await db.SessionReports.CountAsync());
            Assert.Equal(1, await db.Notifications.CountAsync(
                n => n.Category == NotificationCategory.SessionActivityReport));
            var stored = await db.SessionReports
                .AsNoTracking()
                .SingleAsync(r => r.SessionId == sessionId);
            Assert.Equal(reportId, stored.Id);
            var items = await db.SessionReportActivities.AsNoTracking()
                .Where(a => a.SessionReportId == reportId)
                .ToListAsync();
            var item = Assert.Single(items);
            Assert.Equal(SessionActivityKind.App, item.Kind);
            Assert.Equal(500, item.Seconds);
        }

        var unknownField = await PostBatchAsync(desktop, new SyncEventDto(
            "report-unknown-field",
            SyncEventType.SessionActivityReport,
            now,
            JsonSerializer.SerializeToElement(new
            {
                sessionId,
                localDate = todayText,
                startedAtUtc,
                endedAtUtc,
                status = "completed",
                trigger = "manual",
                trackedSeconds = 600,
                apps = Array.Empty<object>(),
                websites = Array.Empty<object>(),
                appsTruncated = false,
                websitesTruncated = false,
                url = "https://secret.example.com",
            })));
        Assert.Equal(SyncEventResultStatus.Rejected, unknownField[0].Status);
        Assert.Equal("unknown_field", unknownField[0].Code);
    }

    private static JsonElement ReportPayload(
        Guid sessionId,
        string localDate,
        DateTimeOffset startedAtUtc,
        DateTimeOffset endedAtUtc,
        object[]? apps = null,
        object[]? websites = null) =>
        JsonSerializer.SerializeToElement(new
        {
            sessionId,
            localDate,
            startedAtUtc,
            endedAtUtc,
            status = "completed",
            trigger = "manual",
            trackedSeconds = 600,
            apps = apps ?? [new { name = "Code.exe", seconds = 300 }],
            websites = websites ?? [new { name = "youtube.com", seconds = 200 }],
            appsTruncated = false,
            websitesTruncated = false,
        });

    private static async Task<IReadOnlyList<SyncEventResult>> PostBatchAsync(
        HttpClient client,
        params SyncEventDto[] events)
    {
        var response = await client.PostAsJsonAsync("/v1/sync/events", new SyncBatchRequest(events));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<SyncBatchResponse>(Json);
        Assert.NotNull(body);
        return body.Results;
    }

    private static JsonElement SummaryPayload(
        DateOnly localDate,
        DateTimeOffset generatedAtUtc,
        long studySeconds) =>
        JsonSerializer.SerializeToElement(new
        {
            localDate = localDate.ToString("yyyy-MM-dd"),
            timeZoneId = "Asia/Ho_Chi_Minh",
            generatedAtUtc,
            sessionsCount = 1,
            activeSeconds = studySeconds,
            studySeconds,
            idleSeconds = 0,
            onlineClassSeconds = 0,
            monitoringEligibleSeconds = studySeconds,
            monitoredSeconds = studySeconds,
            focusedSeconds = studySeconds,
            distractedSeconds = 0,
            absentSeconds = 0,
            drowsySeconds = 0,
            blockedAttempts = 0,
            attentionPercent = 85.7,
            coveragePercent = 90.0,
        });

    private static DateOnly LocalToday()
    {
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone).DateTime);
    }

    private static async Task<string> CreateDesktopTokenAsync(HttpClient anonymous)
    {
        var response = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await response.Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
        return session!.DesktopToken;
    }

    private static HttpClient CreateAuthenticatedClient(CloudApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task ResetDatabaseAsync(string connectionString)
    {
        await using var db = CreateContext(connectionString);
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    private static CloudDbContext CreateContext(string connectionString) =>
            new(new DbContextOptionsBuilder<CloudDbContext>().UseSqlite(connectionString).Options);

    [Fact]
    public async Task Unique_constraint_race_on_ClientEventId_returns_Duplicate_without_aborting_batch()
    {
        var connectionString = Environment.GetEnvironmentVariable(TestDbVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        var now = DateTimeOffset.UtcNow;
        var localDate = LocalToday().ToString("yyyy-MM-dd");
        var familyId = Guid.NewGuid();
        var deviceId = Guid.NewGuid();

        await using (var seedDb = CreateContext(connectionString))
        {
            seedDb.Families.Add(new Family
            {
                Id = familyId,
                CreatedAtUtc = now,
                TimeZoneId = "Asia/Ho_Chi_Minh",
            });
            seedDb.Devices.Add(new Device
            {
                Id = deviceId,
                FamilyId = familyId,
                Kind = DeviceKind.Desktop,
                DisplayName = "Student PC",
                Platform = "windows",
                CreatedAtUtc = now,
                LastSeenAtUtc = now,
            });
            // Pre-insert "raced-event" directly into DB without putting it into knownDuplicates,
            // simulating another request inserting the same ClientEventId right after the precheck!
            seedDb.SyncEvents.Add(new SyncEvent
            {
                Id = Guid.NewGuid(),
                FamilyId = familyId,
                ClientEventId = "raced-event",
                Type = EduFocus.Cloud.Data.Entities.SyncEventType.BlockedAttempt,
                ReceivedAtUtc = now,
                ProcessedAtUtc = now,
                Status = SyncEventStatus.Processed,
            });
            await seedDb.SaveChangesAsync();
        }

        await using var db = CreateContext(connectionString);
        var family = await db.Families.SingleAsync(f => f.Id == familyId);
        var knownDuplicates = new HashSet<string>(StringComparer.Ordinal); // Empty -> forces DB unique constraint race!
        var options = new EduFocus.Cloud.Api.Options.SyncOptions();

        var racedDto = new SyncEventDto(
            "raced-event",
            EduFocus.Cloud.Contracts.Sync.SyncEventType.BlockedAttempt,
            now,
            JsonSerializer.SerializeToElement(new { localDate }));
        var (racedResult, _) = await EduFocus.Cloud.Api.Sync.SyncEndpoints.ProcessEventAsync(
            db, family, deviceId, racedDto, now, options, knownDuplicates, CancellationToken.None);

        Assert.Equal(SyncEventResultStatus.Duplicate, racedResult.Status);

        // Subsequent valid event on the same DbContext still applies cleanly!
        var nextDto = new SyncEventDto(
            "fresh-event-after-race",
            EduFocus.Cloud.Contracts.Sync.SyncEventType.BlockedAttempt,
            now,
            JsonSerializer.SerializeToElement(new { localDate }));
        var (nextResult, _) = await EduFocus.Cloud.Api.Sync.SyncEndpoints.ProcessEventAsync(
            db, family, deviceId, nextDto, now, options, knownDuplicates, CancellationToken.None);

        Assert.Equal(SyncEventResultStatus.Applied, nextResult.Status);
    }
}
