using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Contracts.Common;
using EduFocus.Cloud.Contracts.Devices;
using EduFocus.Cloud.Contracts.Notifications;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Contracts.Push;
using EduFocus.Cloud.Contracts.Reports;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using SyncEventType = EduFocus.Cloud.Contracts.Sync.SyncEventType;
using ContractReportStatus = EduFocus.Cloud.Contracts.Sync.SessionReportStatus;
using ContractReportTrigger = EduFocus.Cloud.Contracts.Sync.SessionReportTrigger;

namespace EduFocus.Cloud.Tests;

[Collection("CloudDatabase")]
public sealed class ReadApiTests
{
    private const string TestDbVariable = "EDUFOCUS_CLOUD_TEST_DB";
    private const string TimeZone = "Asia/Ho_Chi_Minh";
    private const string PushEndpoint = "https://push.example.com/sub/device-1";
    private const string PushP256dh = "BAne4XPEmYu3KTOfxo4SXY2xZ3fRLQQ6QANsm9tBChPE2BifuZZqNZJIGf_kWIzIeGXB95zCJvAHNjR3-sOVZaw";
    private const string PushAuth = "AAAAAAAAAAAAAAAAAAAAAA";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Family_data_is_isolated_by_token()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();
        var familyA = await PairAsync(anonymous);
        var familyB = await PairAsync(anonymous);
        using var desktopA = CreateClient(factory, familyA.DesktopToken);
        using var desktopB = CreateClient(factory, familyB.DesktopToken);
        using var mobileA = CreateClient(factory, familyA.MobileToken);

        var today = LocalToday();
        await IngestAsync(desktopA, Summary("summary-a", today, studySeconds: 3600));
        await IngestAsync(desktopB, Summary("summary-b", today, studySeconds: 7200));
        await IngestAsync(desktopA, SecurityAlert("security-a", DateTimeOffset.UtcNow));
        await IngestAsync(desktopB, SecurityAlert("security-b", DateTimeOffset.UtcNow));

        var report = await mobileA.GetFromJsonAsync<List<DailySummaryDto>>(
            $"/v1/reports/daily?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}", Json);
        var day = Assert.Single(report!);
        Assert.Equal(3600, day.StudySeconds);

        var notifications = await mobileA.GetFromJsonAsync<NotificationListResponse>(
            "/v1/notifications", Json);
        var notification = Assert.Single(notifications!.Items);
        Assert.Equal(NotificationKind.SecurityAlert, notification.Category);

        var crossFamilyRevoke = await mobileA.DeleteAsync($"/v1/devices/{familyB.MobileDeviceId}");
        Assert.Equal(HttpStatusCode.NotFound, crossFamilyRevoke.StatusCode);
    }

    [Fact]
    public async Task Report_range_is_validated()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();
        var paired = await PairAsync(anonymous);
        using var mobile = CreateClient(factory, paired.MobileToken);

        var reversed = await mobile.GetAsync("/v1/reports/daily?from=2026-11-10&to=2026-11-01");
        Assert.Equal(HttpStatusCode.BadRequest, reversed.StatusCode);
        Assert.Equal("invalid_range", await ReadErrorCodeAsync(reversed));

        var tooLong = await mobile.GetAsync("/v1/reports/daily?from=2026-01-01&to=2026-03-01");
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal("invalid_range", await ReadErrorCodeAsync(tooLong));

        var missing = await mobile.GetAsync("/v1/reports/daily?from=2026-11-01");
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);

        var valid = await mobile.GetAsync("/v1/reports/daily?from=2026-11-01&to=2026-12-01");
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        Assert.Empty((await valid.Content.ReadFromJsonAsync<List<DailySummaryDto>>(Json))!);
    }

    [Fact]
    public async Task Report_returns_latest_summary_per_day()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();
        var paired = await PairAsync(anonymous);
        using var desktop = CreateClient(factory, paired.DesktopToken);
        using var mobile = CreateClient(factory, paired.MobileToken);

        var today = LocalToday();
        var generatedAt = DateTimeOffset.UtcNow;
        await IngestAsync(desktop, Summary("summary-1", today, 3600, generatedAt));
        var newer = generatedAt.AddMinutes(5);
        await IngestAsync(desktop, Summary("summary-2", today, 7200, newer));

        var report = await mobile.GetFromJsonAsync<List<DailySummaryDto>>(
            $"/v1/reports/daily?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}", Json);
        var day = Assert.Single(report!);
        Assert.Equal(7200, day.StudySeconds);
        Assert.Equal(TimeZone, day.TimeZoneId);
    }

    [Fact]
    public async Task Notifications_pagination_is_stable_with_new_records()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();
        var paired = await PairAsync(anonymous);
        using var mobile = CreateClient(factory, paired.MobileToken);

        var baseTime = DateTimeOffset.UtcNow.AddMinutes(-30);
        await using (var db = CreateContext(connectionString))
        {
            for (var index = 1; index <= 5; index++)
            {
                db.Notifications.Add(SeedNotification(
                    paired.FamilyId,
                    $"paging:{index}",
                    baseTime.AddMinutes(-index),
                    NotificationStatus.Sent));
            }

            await db.SaveChangesAsync();
        }

        var firstPage = await mobile.GetFromJsonAsync<NotificationListResponse>(
            "/v1/notifications?limit=2", Json);
        Assert.Equal(2, firstPage!.Items.Count);
        Assert.NotNull(firstPage.NextBefore);

        await using (var db = CreateContext(connectionString))
        {
            db.Notifications.Add(SeedNotification(
                paired.FamilyId,
                "paging:new",
                baseTime,
                NotificationStatus.Pending));
            await db.SaveChangesAsync();
        }

        var secondPage = await mobile.GetFromJsonAsync<NotificationListResponse>(
            $"/v1/notifications?limit=2&before={Uri.EscapeDataString(firstPage.NextBefore)}", Json);
        Assert.Equal(2, secondPage!.Items.Count);
        Assert.NotNull(secondPage.NextBefore);

        var thirdPage = await mobile.GetFromJsonAsync<NotificationListResponse>(
            $"/v1/notifications?limit=2&before={Uri.EscapeDataString(secondPage.NextBefore)}", Json);
        var last = Assert.Single(thirdPage!.Items);
        Assert.Null(thirdPage.NextBefore);

        var allIds = firstPage.Items
            .Concat(secondPage.Items)
            .Append(last)
            .Select(item => item.Id)
            .ToList();
        Assert.Equal(5, allIds.Count);
        Assert.Equal(5, allIds.Distinct().Count());

        var invalidCursor = await mobile.GetAsync("/v1/notifications?before=not-a-cursor");
        Assert.Equal(HttpStatusCode.BadRequest, invalidCursor.StatusCode);
        Assert.Equal("invalid_cursor", await ReadErrorCodeAsync(invalidCursor));

        var invalidLimit = await mobile.GetAsync("/v1/notifications?limit=101");
        Assert.Equal(HttpStatusCode.BadRequest, invalidLimit.StatusCode);
        Assert.Equal("invalid_limit", await ReadErrorCodeAsync(invalidLimit));
    }

    [Fact]
    public async Task Devices_can_be_listed_and_revoked_within_family()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();
        var paired = await PairAsync(anonymous);
        using var desktop = CreateClient(factory, paired.DesktopToken);
        using var mobile = CreateClient(factory, paired.MobileToken);

        var devices = await mobile.GetFromJsonAsync<DeviceListResponse>("/v1/devices", Json);
        Assert.Equal(2, devices!.Devices.Count);
        var desktopDevice = Assert.Single(devices.Devices, device => device.Kind == "Desktop");
        var mobileDevice = Assert.Single(devices.Devices, device => device.Kind == "Mobile");
        Assert.Null(desktopDevice.RevokedAtUtc);

        var revokeDesktop = await mobile.DeleteAsync($"/v1/devices/{desktopDevice.Id}");
        Assert.Equal(HttpStatusCode.OK, revokeDesktop.StatusCode);

        var desktopAfterRevoke = await desktop.GetAsync("/v1/link/status");
        Assert.Equal(HttpStatusCode.Unauthorized, desktopAfterRevoke.StatusCode);

        var afterRevoke = await mobile.GetFromJsonAsync<DeviceListResponse>("/v1/devices", Json);
        Assert.NotNull(afterRevoke!.Devices.Single(device => device.Id == desktopDevice.Id).RevokedAtUtc);

        var selfRevoke = await mobile.DeleteAsync($"/v1/devices/{mobileDevice.Id}");
        Assert.Equal(HttpStatusCode.OK, selfRevoke.StatusCode);

        using var oldMobile = CreateClient(factory, paired.MobileToken);
        var mobileAfterRevoke = await oldMobile.GetAsync("/v1/link/status");
        Assert.Equal(HttpStatusCode.Unauthorized, mobileAfterRevoke.StatusCode);
    }

    [Fact]
    public async Task Deleting_family_requires_confirmation_and_wipes_data()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();
        var paired = await PairAsync(anonymous);
        using var desktop = CreateClient(factory, paired.DesktopToken);
        using var mobile = CreateClient(factory, paired.MobileToken);

        var today = LocalToday();
        await IngestAsync(
            desktop,
            Summary("summary-1", today, 3600),
            SecurityAlert("security-1", DateTimeOffset.UtcNow));
        var register = await mobile.PostAsJsonAsync(
            "/v1/push/registrations",
            new RegisterPushRequest(PushEndpoint, PushP256dh, PushAuth, "android"));
        Assert.Equal(HttpStatusCode.OK, register.StatusCode);

        using var wrongRequest = new HttpRequestMessage(HttpMethod.Delete, "/v1/family")
        {
            Content = JsonContent.Create(new { confirmation = "xoa" }, options: Json),
        };
        var wrongConfirmation = await mobile.SendAsync(wrongRequest);
        Assert.Equal(HttpStatusCode.BadRequest, wrongConfirmation.StatusCode);
        Assert.Equal("confirmation_required", await ReadErrorCodeAsync(wrongConfirmation));

        using var deleteRequest = new HttpRequestMessage(HttpMethod.Delete, "/v1/family")
        {
            Content = JsonContent.Create(new { confirmation = "XÓA" }, options: Json),
        };
        var desktopDelete = await desktop.SendAsync(new HttpRequestMessage(HttpMethod.Delete, "/v1/family")
        {
            Content = JsonContent.Create(new { confirmation = "XÓA" }, options: Json),
        });
        Assert.Equal(HttpStatusCode.Forbidden, desktopDelete.StatusCode);

        var deleteResponse = await mobile.SendAsync(deleteRequest);
        Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);

        await using (var db = CreateContext(connectionString))
        {
            Assert.Equal(0, await db.Families.CountAsync());
            Assert.Equal(0, await db.Devices.CountAsync());
            Assert.Equal(0, await db.DeviceTokens.CountAsync());
            Assert.Equal(0, await db.PairingSessions.CountAsync());
            Assert.Equal(0, await db.PushRegistrations.CountAsync());
            Assert.Equal(0, await db.NotificationPreferences.CountAsync());
            Assert.Equal(0, await db.DailySummaries.CountAsync());
            Assert.Equal(0, await db.SyncEvents.CountAsync());
            Assert.Equal(0, await db.Notifications.CountAsync());
            Assert.Equal(0, await db.SessionReports.CountAsync());
            Assert.Equal(0, await db.SessionReportActivities.CountAsync());

            var deletionAudit = await db.CloudAuditLogs.AsNoTracking()
                .SingleAsync(a => a.Action == "FamilyDeleted");
            Assert.Null(deletionAudit.FamilyId);
            Assert.Null(deletionAudit.ActorDeviceId);
        }

        using var oldMobile = CreateClient(factory, paired.MobileToken);
        var afterDelete = await oldMobile.GetAsync("/v1/link/status");
        Assert.Equal(HttpStatusCode.Unauthorized, afterDelete.StatusCode);
    }

    [Fact]
    public async Task Session_reports_can_be_listed_opened_and_deleted()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();
        var paired = await PairAsync(anonymous);
        using var desktop = CreateClient(factory, paired.DesktopToken);
        using var mobile = CreateClient(factory, paired.MobileToken);

        var today = LocalToday();
        var now = DateTimeOffset.UtcNow;
        var sessionId = Guid.NewGuid();
        var results = await IngestAsync(desktop, SessionReport(sessionId, today, now));
        Assert.Equal(SyncEventResultStatus.Applied, results[0].Status);

        var list = await mobile.GetFromJsonAsync<List<SessionReportSummaryDto>>(
            $"/v1/reports/sessions?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}", Json);
        var summary = Assert.Single(list!);
        Assert.Equal(sessionId, summary.SessionId);
        Assert.Equal(5, summary.AppCount);
        Assert.Equal(5, summary.WebsiteCount);
        Assert.Equal(ContractReportStatus.Completed, summary.Status);
        Assert.Equal(ContractReportTrigger.Manual, summary.Trigger);
        Assert.Equal(5, summary.AppNames.Count);
        Assert.Equal("Code.exe", summary.AppNames[0]);
        Assert.Equal(5, summary.WebsiteNames.Count);
        Assert.Equal("youtube.com", summary.WebsiteNames[0]);

        var detail = await mobile.GetFromJsonAsync<SessionReportDetailDto>(
            $"/v1/reports/sessions/{sessionId}", Json);
        Assert.NotNull(detail);
        Assert.Equal(5, detail.Apps.Count);
        Assert.Equal("Code.exe", detail.Apps[0].Name);
        Assert.Equal(5, detail.Websites.Count);
        Assert.Equal("youtube.com", detail.Websites[0].Name);

        var notifications = await mobile.GetFromJsonAsync<NotificationListResponse>(
            "/v1/notifications", Json);
        var notification = Assert.Single(notifications!.Items);
        Assert.Equal(NotificationKind.SessionActivityReport, notification.Category);
        Assert.Equal(summary.Id, notification.ReferenceId);

        var notificationDetail = await mobile.GetFromJsonAsync<NotificationDto>(
            $"/v1/notifications/{notification.Id}", Json);
        Assert.Equal(notification.ReferenceId, notificationDetail!.ReferenceId);

        var desktopDelete = await desktop.DeleteAsync($"/v1/reports/sessions/{sessionId}");
        Assert.Equal(HttpStatusCode.Forbidden, desktopDelete.StatusCode);

        var delete = await mobile.DeleteAsync($"/v1/reports/sessions/{sessionId}");
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var afterDelete = await mobile.GetAsync($"/v1/reports/sessions/{sessionId}");
        Assert.Equal(HttpStatusCode.NotFound, afterDelete.StatusCode);

        var empty = await mobile.GetFromJsonAsync<List<SessionReportSummaryDto>>(
            $"/v1/reports/sessions?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}", Json);
        Assert.Empty(empty!);
    }

    [Fact]
    public async Task Session_reports_support_pagination_and_fast_31_day_queries()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();
        var paired = await PairAsync(anonymous);
        using var desktop = CreateClient(factory, paired.DesktopToken);
        using var mobile = CreateClient(factory, paired.MobileToken);

        var today = LocalToday();
        var from = today.AddDays(-30);
        var baseStart = DateTimeOffset.UtcNow.AddDays(-30);

        await using (var db = CreateContext(connectionString))
        {
            var desktopId = await db.Devices
                .Where(d => d.FamilyId == paired.FamilyId && d.Kind == DeviceKind.Desktop)
                .Select(d => d.Id)
                .SingleAsync();

            for (var i = 0; i < 45; i++)
            {
                var reportId = Guid.NewGuid();
                var started = baseStart.AddHours(i * 12);
                db.SessionReports.Add(new SessionReport
                {
                    Id = reportId,
                    FamilyId = paired.FamilyId,
                    DesktopDeviceId = desktopId,
                    SessionId = Guid.NewGuid(),
                    LocalDate = from.AddDays(i % 31),
                    StartedAtUtc = started,
                    EndedAtUtc = started.AddMinutes(45),
                    Status = EduFocus.Cloud.Data.Entities.SessionReportStatus.Completed,
                    Trigger = EduFocus.Cloud.Data.Entities.SessionReportTrigger.Manual,
                    TrackedSeconds = 2700,
                    CreatedAtUtc = started,
                    UpdatedAtUtc = started,
                });
                db.SessionReportActivities.Add(new SessionReportActivity
                {
                    Id = Guid.NewGuid(),
                    SessionReportId = reportId,
                    Kind = EduFocus.Cloud.Data.Entities.SessionActivityKind.App,
                    Name = "Code.exe",
                    Seconds = 1800,
                    Ordinal = 0,
                });
            }

            await db.SaveChangesAsync();
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var page1Response = await mobile.GetAsync(
            $"/v1/reports/sessions?from={from:yyyy-MM-dd}&to={today:yyyy-MM-dd}&limit=20&offset=0");
        sw.Stop();

        Assert.Equal(HttpStatusCode.OK, page1Response.StatusCode);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(3), $"31-day paged session query took {sw.Elapsed.TotalMilliseconds:F0} ms.");
        Assert.Equal("45", Assert.Single(page1Response.Headers.GetValues("X-Total-Count")));
        Assert.Equal("true", Assert.Single(page1Response.Headers.GetValues("X-Has-More")));
        var page1 = await page1Response.Content.ReadFromJsonAsync<List<SessionReportSummaryDto>>(Json);
        Assert.Equal(20, page1!.Count);

        var page3Response = await mobile.GetAsync(
            $"/v1/reports/sessions?from={from:yyyy-MM-dd}&to={today:yyyy-MM-dd}&limit=20&offset=40");
        Assert.Equal("false", Assert.Single(page3Response.Headers.GetValues("X-Has-More")));
        var page3 = await page3Response.Content.ReadFromJsonAsync<List<SessionReportSummaryDto>>(Json);
        Assert.Equal(5, page3!.Count);

        var badLimit = await mobile.GetAsync(
            $"/v1/reports/sessions?from={from:yyyy-MM-dd}&to={today:yyyy-MM-dd}&limit=201");
        Assert.Equal(HttpStatusCode.BadRequest, badLimit.StatusCode);
        Assert.Equal("invalid_limit", await ReadErrorCodeAsync(badLimit));

        var badOffset = await mobile.GetAsync(
            $"/v1/reports/sessions?from={from:yyyy-MM-dd}&to={today:yyyy-MM-dd}&offset=-1");
        Assert.Equal(HttpStatusCode.BadRequest, badOffset.StatusCode);
        Assert.Equal("invalid_offset", await ReadErrorCodeAsync(badOffset));
    }

    [Fact]
    public async Task Daily_report_aggregates_multiple_desktops_on_same_date()
    {
        var connectionString = TestConnectionString();
        if (connectionString is null)
        {
            return;
        }

        await ResetDatabaseAsync(connectionString);
        await using var factory = new CloudApiFactory(connectionString);
        using var anonymous = factory.CreateClient();
        var paired = await PairAsync(anonymous);
        var today = LocalToday();
        var now = DateTimeOffset.UtcNow;

        Guid secondDesktopId = Guid.NewGuid();
        await using (var db = CreateContext(connectionString))
        {
            db.Devices.Add(new Device
            {
                Id = secondDesktopId,
                FamilyId = paired.FamilyId,
                Kind = DeviceKind.Desktop,
                DisplayName = "Second PC",
                Platform = "windows",
                CreatedAtUtc = now,
            });
            var desktop1Id = await db.Devices
                .Where(d => d.FamilyId == paired.FamilyId && d.Kind == DeviceKind.Desktop)
                .Select(d => d.Id)
                .FirstAsync();
            db.DailySummaries.AddRange(
                new DailySummary
                {
                    Id = Guid.NewGuid(),
                    FamilyId = paired.FamilyId,
                    DesktopDeviceId = desktop1Id,
                    LocalDate = today,
                    SessionsCount = 2,
                    ActiveSeconds = 3600,
                    StudySeconds = 3600,
                    MonitoringEligibleSeconds = 3600,
                    MonitoredSeconds = 3000,
                    FocusedSeconds = 2700,
                    DistractedSeconds = 300,
                    BlockedAttempts = 1,
                    AttentionPercent = 90.0,
                    CoveragePercent = 83.3,
                    UpdatedAtUtc = now.AddMinutes(-5),
                },
                new DailySummary
                {
                    Id = Guid.NewGuid(),
                    FamilyId = paired.FamilyId,
                    DesktopDeviceId = secondDesktopId,
                    LocalDate = today,
                    SessionsCount = 1,
                    ActiveSeconds = 1800,
                    StudySeconds = 1800,
                    MonitoringEligibleSeconds = 1800,
                    MonitoredSeconds = 1000,
                    FocusedSeconds = 500,
                    DistractedSeconds = 500,
                    BlockedAttempts = 2,
                    AttentionPercent = 50.0,
                    CoveragePercent = 55.6,
                    UpdatedAtUtc = now,
                });
            await db.SaveChangesAsync();
        }

        using var mobile = CreateClient(factory, paired.MobileToken);
        var report = await mobile.GetFromJsonAsync<List<DailySummaryDto>>(
            $"/v1/reports/daily?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}", Json);
        var day = Assert.Single(report!);
        Assert.Equal(3, day.SessionsCount);
        Assert.Equal(5400, day.StudySeconds);
        Assert.Equal(4000, day.MonitoredSeconds);
        Assert.Equal(3200, day.FocusedSeconds);
        Assert.Equal(3, day.BlockedAttempts);
        Assert.Equal(80.0, day.AttentionPercent);
        Assert.Equal(74.1, day.CoveragePercent);
    }

    private static NotificationRecord SeedNotification(
        Guid familyId,
        string dedupeKey,
        DateTimeOffset createdAtUtc,
        NotificationStatus status) =>
        new()
        {
            Id = Guid.NewGuid(),
            FamilyId = familyId,
            Category = NotificationCategory.SecurityAlert,
            DedupeKey = dedupeKey,
            CreatedAtUtc = createdAtUtc,
            Status = status,
            SentAtUtc = status == NotificationStatus.Sent ? createdAtUtc : null,
        };

    private static string? TestConnectionString() =>
        Environment.GetEnvironmentVariable(TestDbVariable) is { Length: > 0 } value
            ? value
            : null;

    private static HttpClient CreateClient(CloudApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<PairedFamily> PairAsync(HttpClient anonymous)
    {
        var createResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows"));
        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        var session = await createResponse.Content.ReadFromJsonAsync<PairingSessionResponse>(Json);
        Assert.NotNull(session);

        var claimResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(
                session.Code,
                "Parent phone",
                "android",
                "1.0.0",
                session.SessionId.ToString(),
                TimeZone));
        Assert.Equal(HttpStatusCode.OK, claimResponse.StatusCode);
        var claimed = await claimResponse.Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);
        Assert.NotNull(claimed);

        return new PairedFamily(
            session.DesktopToken,
            claimed.MobileToken,
            claimed.FamilyId,
            claimed.DeviceId);
    }

    private static async Task<IReadOnlyList<SyncEventResult>> IngestAsync(
        HttpClient desktop,
        params SyncEventDto[] events)
    {
        var response = await desktop.PostAsJsonAsync(
            "/v1/sync/events",
            new SyncBatchRequest(events));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<SyncBatchResponse>(Json);
        Assert.NotNull(body);
        return body.Results;
    }

    private static SyncEventDto Summary(
        string clientEventId,
        DateOnly localDate,
        long studySeconds,
        DateTimeOffset? generatedAtUtc = null)
    {
        var generatedAt = generatedAtUtc ?? DateTimeOffset.UtcNow;
        return new SyncEventDto(
            clientEventId,
            SyncEventType.DailySummary,
            generatedAt,
            JsonSerializer.SerializeToElement(new
            {
                localDate = localDate.ToString("yyyy-MM-dd"),
                timeZoneId = TimeZone,
                generatedAtUtc = generatedAt,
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
                attentionPercent = 90.0,
                coveragePercent = 95.0,
            }));
    }

    private static SyncEventDto SessionReport(
        Guid sessionId,
        DateOnly localDate,
        DateTimeOffset endedAtUtc) =>
        new(
            "report-1",
            SyncEventType.SessionActivityReport,
            endedAtUtc,
            JsonSerializer.SerializeToElement(new
            {
                sessionId,
                localDate = localDate.ToString("yyyy-MM-dd"),
                startedAtUtc = endedAtUtc.AddMinutes(-30),
                endedAtUtc,
                status = "completed",
                trigger = "manual",
                trackedSeconds = 1800,
                apps = new[]
                {
                    new { name = "Code.exe", seconds = 1200 },
                    new { name = "Chrome", seconds = 900 },
                    new { name = "Zalo", seconds = 600 },
                    new { name = "Discord", seconds = 300 },
                    new { name = "Teams", seconds = 120 },
                },
                websites = new[]
                {
                    new { name = "youtube.com", seconds = 300 },
                    new { name = "google.com", seconds = 240 },
                    new { name = "facebook.com", seconds = 180 },
                    new { name = "github.com", seconds = 120 },
                    new { name = "wikipedia.org", seconds = 60 },
                },
                appsTruncated = false,
                websitesTruncated = false,
            }));

    private static SyncEventDto SecurityAlert(string clientEventId, DateTimeOffset occurredAtUtc) =>
        new(
            clientEventId,
            SyncEventType.SecurityAlert,
            occurredAtUtc,
            JsonSerializer.SerializeToElement(new
            {
                kind = "clock_jump",
                localDate = LocalToday().ToString("yyyy-MM-dd"),
            }));

    private static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<ApiErrorResponse>(Json);
        return body?.Error.Code;
    }

    private static DateOnly LocalToday()
    {
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(TimeZone);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone).DateTime);
    }

    private static async Task ResetDatabaseAsync(string connectionString)
    {
        await using var db = CreateContext(connectionString);
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();
    }

    private static CloudDbContext CreateContext(string connectionString) =>
            new(new DbContextOptionsBuilder<CloudDbContext>().UseSqlite(connectionString).Options);

    private sealed record PairedFamily(
        string DesktopToken,
        string MobileToken,
        Guid FamilyId,
        Guid MobileDeviceId);
}
