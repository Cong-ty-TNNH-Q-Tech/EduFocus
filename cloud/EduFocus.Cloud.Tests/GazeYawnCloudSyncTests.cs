using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduFocus.Cloud.Api.Push;
using EduFocus.Cloud.Api.Sync;
using EduFocus.Cloud.Contracts.Notifications;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Contracts.Reports;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using ContractSyncEventType = EduFocus.Cloud.Contracts.Sync.SyncEventType;

namespace EduFocus.Cloud.Tests;

[Collection("CloudDatabase")]
public sealed class GazeYawnCloudSyncTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public async Task Legacy_desktop_payloads_without_yawn_or_gaze_fields_default_to_zero()
    {
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(TestDatabase.ConnectionString);
        using var anonymous = factory.CreateClient();
        var (desktopToken, mobileToken) = await PairFamilyAsync(anonymous);
        using var desktop = CreateAuthenticatedClient(factory, desktopToken);
        using var mobile = CreateAuthenticatedClient(factory, mobileToken);

        var today = LocalToday();
        var now = DateTimeOffset.UtcNow;
        var sessionId = Guid.NewGuid();

        var legacySummary = new SyncEventDto(
            "legacy-summary-1",
            ContractSyncEventType.DailySummary,
            now,
            JsonSerializer.SerializeToElement(new
            {
                localDate = today.ToString("yyyy-MM-dd"),
                timeZoneId = "Asia/Ho_Chi_Minh",
                generatedAtUtc = now,
                sessionsCount = 1,
                activeSeconds = 1800,
                studySeconds = 1500,
                idleSeconds = 300,
                onlineClassSeconds = 0,
                monitoringEligibleSeconds = 1800,
                monitoredSeconds = 1800,
                focusedSeconds = 1500,
                distractedSeconds = 200,
                absentSeconds = 40,
                drowsySeconds = 60,
                blockedAttempts = 1,
                attentionPercent = 83.3,
                coveragePercent = 100.0,
            }));

        var legacySession = new SyncEventDto(
            "legacy-session-1",
            ContractSyncEventType.SessionActivityReport,
            now,
            JsonSerializer.SerializeToElement(new
            {
                sessionId,
                localDate = today.ToString("yyyy-MM-dd"),
                startedAtUtc = now.AddMinutes(-30),
                endedAtUtc = now,
                status = "completed",
                trigger = "manual",
                trackedSeconds = 1800,
                apps = new[] { new { name = "Code.exe", seconds = 1200 } },
                websites = new[] { new { name = "khanacademy.org", seconds = 600 } },
                appsTruncated = false,
                websitesTruncated = false,
            }));

        var batchResponse = await desktop.PostAsJsonAsync(
            "/v1/sync/events",
            new SyncBatchRequest([legacySummary, legacySession]),
            Json);
        Assert.Equal(HttpStatusCode.OK, batchResponse.StatusCode);
        var batch = await batchResponse.Content.ReadFromJsonAsync<SyncBatchResponse>(Json);
        Assert.All(batch!.Results, r => Assert.Equal(SyncEventResultStatus.Applied, r.Status));

        var daily = await mobile.GetFromJsonAsync<List<DailySummaryDto>>(
            $"/v1/reports/daily?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}",
            Json);
        var day = Assert.Single(daily!);
        Assert.Equal(0, day.YawnCount);
        Assert.Equal(0, day.GazeDistractedSeconds);
        Assert.Equal(60, day.DrowsySeconds);

        var detail = await mobile.GetFromJsonAsync<SessionReportDetailDto>(
            $"/v1/reports/sessions/{sessionId}",
            Json);
        Assert.NotNull(detail);
        Assert.Equal(0, detail!.YawnCount);
        Assert.Equal(0, detail.DrowsySeconds);
        Assert.Equal(0, detail.GazeDistractedSeconds);
    }

    [Fact]
    public async Task New_gaze_and_yawn_metrics_persist_aggregate_and_roundtrip_via_report_endpoints()
    {
        await TestDatabase.ResetAsync();
        await using var factory = new CloudApiFactory(TestDatabase.ConnectionString);
        using var anonymous = factory.CreateClient();
        var (desktopToken, mobileToken) = await PairFamilyAsync(anonymous);
        using var desktop = CreateAuthenticatedClient(factory, desktopToken);
        using var mobile = CreateAuthenticatedClient(factory, mobileToken);

        var today = LocalToday();
        var now = DateTimeOffset.UtcNow;
        var sessionId = Guid.NewGuid();

        var summaryEvent = new SyncEventDto(
            "gaze-summary-1",
            ContractSyncEventType.DailySummary,
            now,
            JsonSerializer.SerializeToElement(new
            {
                localDate = today.ToString("yyyy-MM-dd"),
                timeZoneId = "Asia/Ho_Chi_Minh",
                generatedAtUtc = now,
                sessionsCount = 2,
                activeSeconds = 3600,
                studySeconds = 3000,
                idleSeconds = 600,
                onlineClassSeconds = 900,
                monitoringEligibleSeconds = 3600,
                monitoredSeconds = 3500,
                focusedSeconds = 2900,
                distractedSeconds = 350,
                absentSeconds = 70,
                drowsySeconds = 180,
                yawnCount = 5,
                gazeDistractedSeconds = 210,
                blockedAttempts = 2,
                attentionPercent = 82.9,
                coveragePercent = 97.2,
            }));

        var sessionEvent = new SyncEventDto(
            "gaze-session-1",
            ContractSyncEventType.SessionActivityReport,
            now,
            JsonSerializer.SerializeToElement(new
            {
                sessionId,
                localDate = today.ToString("yyyy-MM-dd"),
                startedAtUtc = now.AddMinutes(-45),
                endedAtUtc = now,
                status = "completed",
                trigger = "manual",
                trackedSeconds = 2700,
                apps = new[] { new { name = "Code.exe", seconds = 2100 } },
                websites = new[] { new { name = "wikipedia.org", seconds = 600 } },
                appsTruncated = false,
                websitesTruncated = false,
                yawnCount = 3,
                drowsySeconds = 120,
                gazeDistractedSeconds = 150,
            }));

        var alertEvent = new SyncEventDto(
            "gaze-alert-1",
            ContractSyncEventType.AttentionAlert,
            now,
            JsonSerializer.SerializeToElement(new
            {
                kind = "drowsy",
                localDate = today.ToString("yyyy-MM-dd"),
                startedAtUtc = now.AddMinutes(-2),
                durationSeconds = 120,
                reason = "frequent_yawning",
                yawnCount10m = 3,
            }));

        var batchResponse = await desktop.PostAsJsonAsync(
            "/v1/sync/events",
            new SyncBatchRequest([summaryEvent, sessionEvent, alertEvent]),
            Json);
        Assert.Equal(HttpStatusCode.OK, batchResponse.StatusCode);
        var batch = await batchResponse.Content.ReadFromJsonAsync<SyncBatchResponse>(Json);
        Assert.All(batch!.Results, r => Assert.Equal(SyncEventResultStatus.Applied, r.Status));

        // Add a second desktop row directly to verify multi-device daily aggregation sums YawnCount & GazeDistractedSeconds.
        await using (var db = TestDatabase.CreateContext())
        {
            var firstRow = await db.DailySummaries.AsNoTracking().SingleAsync();
            var secondDesktop = new Device
            {
                Id = Guid.NewGuid(),
                FamilyId = firstRow.FamilyId,
                Kind = DeviceKind.Desktop,
                DisplayName = "Laptop 2",
                Platform = "windows",
                CreatedAtUtc = now,
            };
            db.Devices.Add(secondDesktop);
            db.DailySummaries.Add(new DailySummary
            {
                Id = Guid.NewGuid(),
                FamilyId = firstRow.FamilyId,
                DesktopDeviceId = secondDesktop.Id,
                LocalDate = today,
                SessionsCount = 1,
                ActiveSeconds = 1200,
                StudySeconds = 1000,
                MonitoringEligibleSeconds = 1000,
                MonitoredSeconds = 1000,
                FocusedSeconds = 850,
                DistractedSeconds = 100,
                DrowsySeconds = 50,
                YawnCount = 2,
                GazeDistractedSeconds = 90,
                UpdatedAtUtc = now,
            });
            await db.SaveChangesAsync();
        }

        var daily = await mobile.GetFromJsonAsync<List<DailySummaryDto>>(
            $"/v1/reports/daily?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}",
            Json);
        var aggregated = Assert.Single(daily!);
        Assert.Equal(7, aggregated.YawnCount);
        Assert.Equal(300, aggregated.GazeDistractedSeconds);
        Assert.Equal(230, aggregated.DrowsySeconds);

        var sessions = await mobile.GetFromJsonAsync<List<SessionReportSummaryDto>>(
            $"/v1/reports/sessions?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}",
            Json);
        var summary = Assert.Single(sessions!);
        Assert.Equal(3, summary.YawnCount);
        Assert.Equal(120, summary.DrowsySeconds);
        Assert.Equal(150, summary.GazeDistractedSeconds);

        var detail = await mobile.GetFromJsonAsync<SessionReportDetailDto>(
            $"/v1/reports/sessions/{sessionId}",
            Json);
        Assert.Equal(3, detail!.YawnCount);
        Assert.Equal(120, detail.DrowsySeconds);
        Assert.Equal(150, detail.GazeDistractedSeconds);

        var notifications = await mobile.GetFromJsonAsync<NotificationListResponse>(
            "/v1/notifications",
            Json);
        var attentionNotification = Assert.Single(
            notifications!.Items,
            n => n.Category == NotificationKind.AttentionAlert);
        Assert.Equal("frequent_yawning", attentionNotification.Reason);
    }

    [Fact]
    public void NotificationPlanner_and_PushRules_describe_reasons_politely_and_respect_quiet_hours()
    {
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);

        var invalidReasonDto = new SyncEventDto(
            "bad-reason",
            ContractSyncEventType.AttentionAlert,
            now,
            JsonSerializer.SerializeToElement(new
            {
                kind = "distracted",
                localDate = today.ToString("yyyy-MM-dd"),
                startedAtUtc = now.AddMinutes(-5),
                durationSeconds = 300,
                reason = "arbitrary_reason",
            }));
        var validation = SyncPayloadValidator.Validate(invalidReasonDto, now);
        Assert.False(validation.IsValid);
        Assert.Equal("invalid_payload", validation.Code);

        var yawningCopy = NotificationPlanner.DescribeVietnamese(new AttentionAlertPayload(
            AttentionAlertKind.Drowsy,
            today,
            now.AddMinutes(-2),
            120,
            AttentionAlertReasons.FrequentYawning,
            3));
        Assert.Contains("nghỉ", yawningCopy.Title, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ngáp", yawningCopy.Body, StringComparison.OrdinalIgnoreCase);

        var gazeCopy = NotificationPlanner.DescribeVietnamese(new AttentionAlertPayload(
            AttentionAlertKind.Distracted,
            today,
            now.AddMinutes(-6),
            360,
            AttentionAlertReasons.GazeOffScreen));
        Assert.Contains("ánh mắt", gazeCopy.Title, StringComparison.OrdinalIgnoreCase);

        var record = new NotificationRecord
        {
            Id = Guid.NewGuid(),
            FamilyId = Guid.NewGuid(),
            Category = NotificationCategory.AttentionAlert,
            DedupeKey = "attention_alert:drowsy:evt-1",
            LocalDate = today,
            Reason = AttentionAlertReasons.FrequentYawning,
            CreatedAtUtc = now,
        };
        var pushData = PushRules.BuildPushData(record);
        Assert.Equal("attention_alert", pushData["type"]);
        Assert.Equal("frequent_yawning", pushData["reason"]);

        var prefs = new NotificationPreference
        {
            FamilyId = record.FamilyId,
            AttentionAlert = true,
            QuietStartMinutes = 22 * 60,
            QuietEndMinutes = 6 * 60,
            TimeZoneId = "Asia/Ho_Chi_Minh",
            UpdatedAtUtc = now,
        };
        // 23:00 Asia/Ho_Chi_Minh = 16:00 UTC -> inside QuietHours, AttentionAlert never bypasses or defers!
        var quietUtc = new DateTimeOffset(2026, 12, 12, 16, 0, 0, TimeSpan.Zero);
        Assert.True(PushRules.IsQuietHours(quietUtc, prefs.TimeZoneId, prefs.QuietStartMinutes, prefs.QuietEndMinutes));
        Assert.False(PushRules.BypassesQuietHours(prefs, NotificationCategory.AttentionAlert));
        Assert.False(PushRules.DefersDuringQuietHours(NotificationCategory.AttentionAlert));
    }

    private static async Task<(string DesktopToken, string MobileToken)> PairFamilyAsync(HttpClient anonymous)
    {
        var sessionResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/sessions",
            new CreatePairingSessionRequest("Student PC", "windows"));
        Assert.Equal(HttpStatusCode.OK, sessionResponse.StatusCode);
        var session = await sessionResponse.Content.ReadFromJsonAsync<PairingSessionResponse>(Json);

        var claimResponse = await anonymous.PostAsJsonAsync(
            "/v1/pairing/claim",
            new ClaimPairingRequest(session!.Code, "Parent Phone", "android"));
        Assert.Equal(HttpStatusCode.OK, claimResponse.StatusCode);
        var claimed = await claimResponse.Content.ReadFromJsonAsync<ClaimPairingResponse>(Json);

        return (session.DesktopToken, claimed!.MobileToken);
    }

    private static HttpClient CreateAuthenticatedClient(CloudApiFactory factory, string token)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static DateOnly LocalToday()
    {
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, timeZone).DateTime);
    }
}
