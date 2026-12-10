using System.Net;
using System.Text.Json;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Preferences;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Parent.Core;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Tests.TestSupport;

namespace EduFocus.Parent.Tests.Presentation;

public sealed class ParentDataServiceTests
{
    private const string DayJson = """
        [{"localDate":"2026-11-17","timeZoneId":"Asia/Ho_Chi_Minh",
          "generatedAtUtc":"2026-11-17T10:30:00+00:00","sessionsCount":3,
          "activeSeconds":9000,"studySeconds":8100,"idleSeconds":600,
          "onlineClassSeconds":1800,"monitoringEligibleSeconds":7200,
          "monitoredSeconds":6900,"focusedSeconds":5700,"distractedSeconds":900,
          "absentSeconds":300,"drowsySeconds":100,"blockedAttempts":2,
          "attentionPercent":82.5,"coveragePercent":96}]
        """;

    [Fact]
    public async Task Get_daily_builds_range_query()
    {
        var (service, handler) = Create(_ => HttpStubs.Json(HttpStatusCode.OK, DayJson));

        var days = await service.GetDailyAsync(new DateOnly(2026, 11, 11), new DateOnly(2026, 11, 17));

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(
            "https://cloud.example.com/v1/reports/daily?from=2026-11-11&to=2026-11-17",
            request.RequestUri?.ToString());
        var day = Assert.Single(days);
        Assert.Equal(8100, day.StudySeconds);
        Assert.Equal(82.5, day.AttentionPercent);
    }

    [Fact]
    public async Task Notification_cursor_is_url_escaped()
    {
        var (service, handler) = Create(_ => HttpStubs.Json(
            HttpStatusCode.OK,
            """{"items":[],"nextBefore":null}"""));

        await service.GetNotificationsAsync(50, "cursor+/=");

        Assert.Equal(
            "https://cloud.example.com/v1/notifications?limit=50&before=cursor%2B%2F%3D",
            handler.Requests[0].RequestUri?.ToString());
    }

    [Fact]
    public async Task Update_preferences_uses_put_with_body()
    {
        var (service, handler) = Create(_ => HttpStubs.Json(
            HttpStatusCode.OK,
            """
            {"attentionAlert":false,"dailySummary":true,"protectionOff":true,
             "securityAlert":true,"quietStartMinutes":1320,"quietEndMinutes":360,
             "dailySummaryMinutes":1230,"timeZoneId":"Asia/Ho_Chi_Minh",
             "securityAlertBypassQuietHours":true}
            """));

        var updated = await service.UpdatePreferencesAsync(new UpdateNotificationPreferencesRequest(
            false, true, true, true, 1320, 360, 1230, "Asia/Ho_Chi_Minh"));

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal("https://cloud.example.com/v1/preferences", request.RequestUri?.ToString());
        Assert.Contains("\"attentionAlert\":false", handler.RequestBodies[0]);
        Assert.False(updated.AttentionAlert);
    }

    [Fact]
    public async Task Get_preferences_reads_defaults()
    {
        var (service, handler) = Create(_ => HttpStubs.Json(
            HttpStatusCode.OK,
            """
            {"attentionAlert":true,"dailySummary":true,"protectionOff":true,
             "securityAlert":true,"quietStartMinutes":1320,"quietEndMinutes":360,
             "dailySummaryMinutes":1230,"timeZoneId":"Asia/Ho_Chi_Minh",
             "securityAlertBypassQuietHours":true}
            """));

        var preferences = await service.GetPreferencesAsync();

        Assert.Equal("/v1/preferences", handler.Requests[0].RequestUri?.AbsolutePath);
        Assert.Equal(1320, preferences.QuietStartMinutes);
        Assert.Equal("Asia/Ho_Chi_Minh", preferences.TimeZoneId);
    }

    [Fact]
    public async Task Protection_state_and_commands_round_trip_contract_dtos()
    {
        var desktopId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var commandId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var mobileId = Guid.Parse("99999999-8888-7777-6666-555555555555");

        var (service, handler) = Create(req =>
        {
            if (req.RequestUri!.AbsolutePath == "/v1/protection/state")
            {
                return HttpStubs.Json(
                    HttpStatusCode.OK,
                    $$"""
                    {"deviceId":"{{desktopId}}","deviceName":"PC Học tập",
                     "hasState":true,"enabled":true,"source":"schedule",
                     "scheduleOverrideUntilUtc":null,
                     "lastChangedAtUtc":"2026-11-17T02:30:00Z",
                     "updatedAtUtc":"2026-11-17T02:59:00Z",
                     "lastSeenAtUtc":"2026-11-17T02:59:30Z",
                     "serverTimeUtc":"2026-11-17T03:00:00Z"}
                    """);
            }

            if (req.Method == HttpMethod.Post && req.RequestUri.AbsolutePath == "/v1/commands")
            {
                return HttpStubs.Json(
                    HttpStatusCode.Created,
                    $$"""
                    {"id":"{{commandId}}","targetDeviceId":"{{desktopId}}",
                     "requestedByDeviceId":"{{mobileId}}","kind":"disable_protection",
                     "status":"pending","createdAtUtc":"2026-11-17T03:00:00Z",
                     "expiresAtUtc":"2026-11-17T03:05:00Z"}
                    """);
            }

            return HttpStubs.Json(
                HttpStatusCode.OK,
                $$"""
                {"id":"{{commandId}}","targetDeviceId":"{{desktopId}}",
                 "requestedByDeviceId":"{{mobileId}}","kind":"disable_protection",
                 "status":"succeeded","resultCode":"ok",
                 "createdAtUtc":"2026-11-17T03:00:00Z",
                 "expiresAtUtc":"2026-11-17T03:05:00Z",
                 "completedAtUtc":"2026-11-17T03:00:02Z"}
                """);
        });

        var state = await service.GetProtectionStateAsync();
        Assert.NotNull(state);
        Assert.Equal(desktopId, state!.DeviceId);
        Assert.True(state.Enabled);
        Assert.Equal(ProtectionStateSource.Schedule, state.Source);

        var created = await service.CreateCommandAsync(
            new CreateCommandRequest(RemoteCommandKind.DisableProtection, desktopId));
        Assert.Equal(commandId, created.Id);
        Assert.Equal(RemoteCommandStatus.Pending, created.Status);
        Assert.Contains("\"kind\":\"disable_protection\"", handler.RequestBodies[1]);

        var polled = await service.GetCommandAsync(commandId);
        Assert.Equal(RemoteCommandStatus.Succeeded, polled.Status);
        Assert.Equal("ok", polled.ResultCode);
    }

    private static (ParentDataService Service, RecordingHttpMessageHandler Handler) Create(
        Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        var handler = new RecordingHttpMessageHandler(responder);
        var state = new AppState { CloudBaseUrl = "https://cloud.example.com" };
        var api = new CloudApiClient(
            new RecordingHttpClientFactory(handler),
            new MemoryTokenStore("efm_token"),
            state);
        return (new ParentDataService(api), handler);
    }
}
