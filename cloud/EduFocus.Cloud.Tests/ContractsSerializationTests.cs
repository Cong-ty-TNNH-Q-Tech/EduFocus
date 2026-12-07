using System.Text.Json;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Contracts.Notifications;
using EduFocus.Cloud.Contracts.Pairing;
using EduFocus.Cloud.Contracts.Preferences;
using EduFocus.Cloud.Contracts.Sync;

namespace EduFocus.Cloud.Tests;

public sealed class ContractsSerializationTests
{
    [Fact]
    public void Pairing_response_uses_camel_case()
    {
        var response = new PairingSessionResponse(
            Guid.Parse("6f1c2d3e-4a5b-4c6d-8e7f-901234567890"),
            "ABCD2345",
            "edufocus://pair?v=1&u=aHR0cHM6Ly9jbG91ZC5leGFtcGxl&s=6f1c&c=ABCD2345",
            DateTimeOffset.Parse("2026-11-17T10:00:00Z"),
            "efd_test-token",
            "https://cloud.example.com");

        var json = JsonSerializer.Serialize(response, ApiJson.Options);

        Assert.Contains("\"sessionId\"", json);
        Assert.Contains("\"pairingUri\"", json);
        Assert.Contains("\"desktopToken\"", json);
        Assert.Contains("\"cloudBaseUrl\"", json);
        Assert.DoesNotContain("\"SessionId\"", json);
    }

    [Fact]
    public void Sync_event_type_uses_snake_case_values()
    {
        var payload = JsonSerializer.SerializeToElement(
            new DailySummaryPayload(
                new DateOnly(2026, 11, 17),
                "Asia/Ho_Chi_Minh",
                DateTimeOffset.Parse("2026-11-17T13:30:00Z"),
                1,
                5700,
                5640,
                0,
                2700,
                5640,
                5000,
                4300,
                600,
                120,
                60,
                12,
                88,
                92),
            ApiJson.Options);

        var syncEvent = new SyncEventDto(
            "audit-1234",
            SyncEventType.DailySummary,
            DateTimeOffset.Parse("2026-11-17T13:30:00Z"),
            payload);

        var json = JsonSerializer.Serialize(syncEvent, ApiJson.Options);

        Assert.Contains("\"type\":\"daily_summary\"", json);
        Assert.Contains("\"generatedAtUtc\"", json);
        Assert.Contains("\"clientEventId\"", json);
        Assert.Equal(
            "\"blocked_attempt\"",
            JsonSerializer.Serialize(SyncEventType.BlockedAttempt, ApiJson.Options));
    }

    [Fact]
    public void Activity_contracts_use_snake_case_values()
    {
        Assert.Equal(
            "\"activity_event\"",
            JsonSerializer.Serialize(SyncEventType.ActivityEvent, ApiJson.Options));
        Assert.Equal(
            "\"session_activity_report\"",
            JsonSerializer.Serialize(SyncEventType.SessionActivityReport, ApiJson.Options));
        Assert.Equal(
            "\"website\"",
            JsonSerializer.Serialize(ActivityEventKind.Website, ApiJson.Options));
        Assert.Equal(
            "\"distraction\"",
            JsonSerializer.Serialize(ActivityEventCategory.Distraction, ApiJson.Options));
        Assert.Equal(
            "\"completed\"",
            JsonSerializer.Serialize(SessionReportStatus.Completed, ApiJson.Options));
        Assert.Equal(
            "\"recovery\"",
            JsonSerializer.Serialize(SessionReportTrigger.Recovery, ApiJson.Options));
        Assert.Equal(
            "\"session_activity_report\"",
            JsonSerializer.Serialize(NotificationKind.SessionActivityReport, ApiJson.Options));
        Assert.Equal(
            "\"activity_alert\"",
            JsonSerializer.Serialize(NotificationKind.ActivityAlert, ApiJson.Options));
    }

    [Fact]
    public void Session_report_payload_round_trips()
    {
        var sessionId = Guid.NewGuid();
        var payload = new SessionActivityReportPayload(
            sessionId,
            new DateOnly(2026, 11, 17),
            DateTimeOffset.Parse("2026-11-17T10:00:00Z"),
            DateTimeOffset.Parse("2026-11-17T10:30:00Z"),
            SessionReportStatus.Completed,
            SessionReportTrigger.Manual,
            1800,
            [new SessionActivityItemDto("Code.exe", 1200)],
            [new SessionActivityItemDto("youtube.com", 300)],
            false,
            true);

        var json = JsonSerializer.Serialize(payload, ApiJson.Options);
        var roundTrip = JsonSerializer.Deserialize<SessionActivityReportPayload>(
            json,
            ApiJson.Options);

        Assert.NotNull(roundTrip);
        Assert.Equal(payload.SessionId, roundTrip.SessionId);
        Assert.Equal(payload.Status, roundTrip.Status);
        Assert.Equal(payload.Trigger, roundTrip.Trigger);
        Assert.Equal(payload.TrackedSeconds, roundTrip.TrackedSeconds);
        Assert.Equal(payload.AppsTruncated, roundTrip.AppsTruncated);
        Assert.Equal(payload.WebsitesTruncated, roundTrip.WebsitesTruncated);
        Assert.Equal(payload.Apps.Single(), roundTrip.Apps.Single());
        Assert.Equal(payload.Websites.Single(), roundTrip.Websites.Single());
        Assert.Contains("\"websitesTruncated\":true", json);
        Assert.Contains("\"sessionId\"", json);
    }

    [Fact]
    public void Attention_alert_kind_uses_contract_value()
    {
        var json = JsonSerializer.Serialize(AttentionAlertKind.Absent, ApiJson.Options);

        Assert.Equal("\"absent\"", json);
    }

    [Fact]
    public void Notification_kind_uses_contract_value()
    {
        var json = JsonSerializer.Serialize(NotificationKind.ProtectionOff, ApiJson.Options);

        Assert.Equal("\"protection_off\"", json);
        Assert.Equal(
            "\"blocked_attempt\"",
            JsonSerializer.Serialize(NotificationKind.BlockedAttempt, ApiJson.Options));
    }

    [Fact]
    public void Preferences_round_trip_uses_minute_fields()
    {
        var preferences = new NotificationPreferencesDto(
            true,
            true,
            true,
            true,
            1320,
            360,
            1230,
            "Asia/Ho_Chi_Minh");

        var json = JsonSerializer.Serialize(preferences, ApiJson.Options);
        var roundTrip = JsonSerializer.Deserialize<NotificationPreferencesDto>(json, ApiJson.Options);

        Assert.Equal(preferences, roundTrip);
        Assert.Contains("\"quietStartMinutes\":1320", json);
        Assert.Contains("\"dailySummaryMinutes\":1230", json);
        Assert.Contains("\"securityAlertBypassQuietHours\":true", json);
        Assert.Contains("\"blockedAttempt\":true", json);
        Assert.Contains("\"activityAlert\":true", json);
        Assert.Contains("\"sessionActivityReport\":true", json);
    }
}
