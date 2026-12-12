using System.Text.Json;
using EduFocus.Cloud.Api.Sync;
using EduFocus.Cloud.Contracts.Sync;

namespace EduFocus.Cloud.Tests;

public sealed class SyncPayloadValidatorTests
{
    private static readonly DateTimeOffset TestNow = DateTimeOffset.Parse("2026-11-17T13:30:00Z");

    [Theory]
    [InlineData(
        """{"localDate":"2026-11-17","timeZoneId":"Asia/Ho_Chi_Minh","generatedAtUtc":"2026-11-17T13:30:00Z","sessionsCount":2,"activeSeconds":7200,"studySeconds":6500,"idleSeconds":700,"onlineClassSeconds":3600,"monitoringEligibleSeconds":7000,"monitoredSeconds":6300,"focusedSeconds":5400,"distractedSeconds":600,"absentSeconds":240,"drowsySeconds":60,"blockedAttempts":12,"attentionPercent":85.7,"coveragePercent":90}""")]
    [InlineData(
        """{"localDate":"2026-11-17","generatedAtUtc":"2026-11-17T13:30:00Z"}""")]
    public void Valid_daily_summary_is_accepted(string payload)
    {
        var result = Validate(SyncEventType.DailySummary, payload);

        Assert.True(result.IsValid);
        Assert.NotNull(result.Value!.DailySummary);
    }

    [Fact]
    public void Unknown_payload_field_is_rejected()
    {
        var result = Validate(
            SyncEventType.DailySummary,
            """
            {"localDate":"2026-11-17","generatedAtUtc":"2026-11-17T13:30:00Z",
             "url":"https://secret.example.com","windowTitle":"Math homework"}
            """);

        Assert.False(result.IsValid);
        Assert.Equal("unknown_field", result.Code);
    }

    [Theory]
    [InlineData("\"activeSeconds\":86401")]
    [InlineData("\"studySeconds\":-1")]
    [InlineData("\"blockedAttempts\":-2")]
    [InlineData("\"attentionPercent\":101")]
    [InlineData("\"coveragePercent\":-1")]
    [InlineData("\"monitoringEligibleSeconds\":1000,\"monitoredSeconds\":1200,\"focusedSeconds\":800")]
    [InlineData("\"monitoringEligibleSeconds\":1000,\"monitoredSeconds\":800,\"focusedSeconds\":900")]
    public void Out_of_range_daily_summary_fields_are_rejected(string field)
    {
        var result = Validate(
            SyncEventType.DailySummary,
            $$"""{"localDate":"2026-11-17","generatedAtUtc":"2026-11-17T13:30:00Z",{{field}}}""");

        Assert.False(result.IsValid);
        Assert.Equal("invalid_payload", result.Code);
    }

    [Fact]
    public void ReportEndpoints_AggregateDay_clamps_multi_desktop_percentages_to_at_most_100()
    {
        var date = new DateOnly(2026, 12, 12);
        var rows = new[]
        {
            new EduFocus.Cloud.Data.Entities.DailySummary
            {
                Id = Guid.NewGuid(),
                FamilyId = Guid.NewGuid(),
                DesktopDeviceId = Guid.NewGuid(),
                LocalDate = date,
                MonitoringEligibleSeconds = 1000,
                MonitoredSeconds = 1200,
                FocusedSeconds = 1500,
                UpdatedAtUtc = TestNow,
            },
            new EduFocus.Cloud.Data.Entities.DailySummary
            {
                Id = Guid.NewGuid(),
                FamilyId = Guid.NewGuid(),
                DesktopDeviceId = Guid.NewGuid(),
                LocalDate = date,
                MonitoringEligibleSeconds = 1000,
                MonitoredSeconds = 1000,
                FocusedSeconds = 1000,
                UpdatedAtUtc = TestNow,
            },
        };

        var aggregated = EduFocus.Cloud.Api.Reports.ReportEndpoints.AggregateDay(
            rows.GroupBy(r => r.LocalDate).Single(),
            "Asia/Ho_Chi_Minh");

        Assert.Equal(100.0, aggregated.AttentionPercent);
        Assert.Equal(100.0, aggregated.CoveragePercent);
    }

    [Fact]
    public void Missing_required_field_is_rejected()
    {
        var result = Validate(
            SyncEventType.DailySummary,
            """{"generatedAtUtc":"2026-11-17T13:30:00Z"}""");

        Assert.False(result.IsValid);
        Assert.Equal("invalid_payload", result.Code);
    }

    [Fact]
    public void Invalid_time_zone_is_rejected()
    {
        var result = Validate(
            SyncEventType.DailySummary,
            """
            {"localDate":"2026-11-17","timeZoneId":"Mars/Olympus",
             "generatedAtUtc":"2026-11-17T13:30:00Z"}
            """);

        Assert.False(result.IsValid);
        Assert.Equal("invalid_time_zone", result.Code);
    }

    [Theory]
    [InlineData(59, false)]
    [InlineData(60, true)]
    [InlineData(420, true)]
    public void Attention_alert_duration_is_validated(int durationSeconds, bool expectedValid)
    {
        var result = Validate(
            SyncEventType.AttentionAlert,
            $$"""
            {"kind":"distracted","localDate":"2026-11-17",
             "startedAtUtc":"2026-11-17T09:05:00Z","durationSeconds":{{durationSeconds}}}
            """);

        Assert.Equal(expectedValid, result.IsValid);
        if (!expectedValid)
        {
            Assert.Equal("invalid_payload", result.Code);
        }
    }

    [Fact]
    public void Unknown_attention_kind_is_rejected()
    {
        var result = Validate(
            SyncEventType.AttentionAlert,
            """
            {"kind":"sleepy","localDate":"2026-11-17",
             "startedAtUtc":"2026-11-17T09:05:00Z","durationSeconds":300}
            """);

        Assert.False(result.IsValid);
        Assert.Equal("invalid_payload", result.Code);
    }

    [Fact]
    public void Undefined_event_type_is_rejected()
    {
        var result = SyncPayloadValidator.Validate(
            Event((SyncEventType)99, """{"kind":"clock_jump","localDate":"2026-11-17"}"""),
            TestNow);

        Assert.False(result.IsValid);
        Assert.Equal("invalid_event", result.Code);
    }

    [Theory]
    [InlineData("""{"enabled":true,"source":"manual","changedAtUtc":"2026-11-17T13:00:00Z","localDate":"2026-11-17"}""")]
    [InlineData("""{"enabled":true,"source":"remote","changedAtUtc":"2026-11-01T08:00:00Z","localDate":"2026-11-17"}""")]
    [InlineData("""{"enabled":false,"source":"remote","scheduleOverrideUntilUtc":"2026-11-17T15:00:00Z","changedAtUtc":"2026-11-17T13:25:00Z","localDate":"2026-11-17"}""")]
    [InlineData("""{"enabled":false,"source":"none","changedAtUtc":"2026-11-17T13:00:00Z","localDate":"2026-11-17"}""")]
    public void Valid_protection_state_is_accepted(string payload)
    {
        var result = Validate(SyncEventType.ProtectionState, payload);

        Assert.True(result.IsValid);
        Assert.NotNull(result.Value!.ProtectionState);
    }

    [Fact]
    public void Protection_state_rejects_unknown_field()
    {
        var result = Validate(
            SyncEventType.ProtectionState,
            """
            {"enabled":true,"source":"manual","changedAtUtc":"2026-11-17T13:00:00Z",
             "localDate":"2026-11-17","pin":"123456"}
            """);

        Assert.False(result.IsValid);
        Assert.Equal("unknown_field", result.Code);
    }

    [Theory]
    [InlineData("""{"enabled":true,"source":"none","changedAtUtc":"2026-11-17T13:00:00Z","localDate":"2026-11-17"}""")]
    [InlineData("""{"enabled":true,"changedAtUtc":"2026-11-17T13:00:00Z","localDate":"2026-11-17"}""")]
    [InlineData("""{"enabled":true,"source":"manual","changedAtUtc":"2026-11-17T14:00:00Z","localDate":"2026-11-17"}""")]
    public void Invalid_protection_state_is_rejected(string payload)
    {
        var result = Validate(SyncEventType.ProtectionState, payload);

        Assert.False(result.IsValid);
        Assert.Equal("invalid_payload", result.Code);
    }

    [Fact]
    public void Protection_off_accepts_remote_source()
    {
        var result = Validate(
            SyncEventType.ProtectionOff,
            """{"source":"remote","localDate":"2026-11-17"}""");

        Assert.True(result.IsValid);
        Assert.Equal(ProtectionOffSource.Remote, result.Value!.ProtectionOff!.Source);
    }

    [Theory]
    [InlineData(
        SyncEventType.AttentionAlert,
        """{"kind":99,"localDate":"2026-11-17","startedAtUtc":"2026-11-17T09:05:00Z","durationSeconds":300}""")]
    [InlineData(SyncEventType.ProtectionOff, """{"source":99,"localDate":"2026-11-17"}""")]
    [InlineData(SyncEventType.SecurityAlert, """{"kind":99,"localDate":"2026-11-17"}""")]
    public void Undefined_payload_enum_is_rejected(SyncEventType type, string payload)
    {
        var result = Validate(type, payload);

        Assert.False(result.IsValid);
        Assert.Equal("invalid_payload", result.Code);
    }

    [Fact]
    public void Future_generated_at_is_rejected()
    {
        var result = Validate(
            SyncEventType.DailySummary,
            $$"""{"localDate":"2026-11-17","generatedAtUtc":"{{TestNow.AddDays(1):O}}"}""");

        Assert.False(result.IsValid);
        Assert.Equal("invalid_payload", result.Code);
    }

    [Theory]
    [InlineData(
        SyncEventType.AttentionAlert,
        """{"kind":"distracted","localDate":"2000-01-01","startedAtUtc":"2026-11-17T09:05:00Z","durationSeconds":300}""")]
    [InlineData(
        SyncEventType.AttentionAlert,
        """{"kind":"distracted","localDate":"2099-01-01","startedAtUtc":"2026-11-17T09:05:00Z","durationSeconds":300}""")]
    [InlineData(SyncEventType.ProtectionOff, """{"source":"parent","localDate":"2000-01-01"}""")]
    [InlineData(SyncEventType.SecurityAlert, """{"kind":"clock_jump","localDate":"2099-01-01"}""")]
    [InlineData(SyncEventType.BlockedAttempt, """{"localDate":"2099-01-01"}""")]
    public void Alert_local_date_outside_window_is_rejected(SyncEventType type, string payload)
    {
        var result = Validate(type, payload);

        Assert.False(result.IsValid);
        Assert.Equal("invalid_payload", result.Code);
    }

    [Theory]
    [InlineData("""{"source":"parent","localDate":"2026-11-17"}""", SyncEventType.ProtectionOff)]
    [InlineData("""{"source":"exit","localDate":"2026-11-17"}""", SyncEventType.ProtectionOff)]
    [InlineData("""{"kind":"clock_jump","localDate":"2026-11-17"}""", SyncEventType.SecurityAlert)]
    [InlineData("""{"localDate":"2026-11-17"}""", SyncEventType.BlockedAttempt)]
    public void Alert_payloads_are_accepted(string payload, SyncEventType type)
    {
        var result = Validate(type, payload);

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_client_event_id_is_rejected(string clientEventId)
    {
        var result = Validate(
            SyncEventType.SecurityAlert,
            """{"kind":"clock_jump","localDate":"2026-11-17"}""",
            clientEventId);

        Assert.False(result.IsValid);
        Assert.Equal("invalid_event", result.Code);
    }

    [Fact]
    public void Client_event_id_longer_than_limit_is_rejected()
    {
        var result = Validate(
            SyncEventType.SecurityAlert,
            """{"kind":"clock_jump","localDate":"2026-11-17"}""",
            new string('a', 65));

        Assert.False(result.IsValid);
        Assert.Equal("invalid_event", result.Code);
    }

    [Fact]
    public void Non_object_payload_is_rejected()
    {
        var result = Validate(SyncEventType.ProtectionOff, "\"parent\"");

        Assert.False(result.IsValid);
        Assert.Equal("invalid_payload", result.Code);
    }

    [Fact]
    public void Far_past_and_future_occurred_at_are_rejected()
    {
        var pastEvent = new SyncEventDto(
            "event-past",
            SyncEventType.SecurityAlert,
            TestNow.AddDays(-10),
            JsonDocument.Parse("""{"kind":"clock_jump","localDate":"2026-11-17"}""").RootElement.Clone());
        var futureEvent = new SyncEventDto(
            "event-future",
            SyncEventType.SecurityAlert,
            TestNow.AddMinutes(10),
            JsonDocument.Parse("""{"kind":"clock_jump","localDate":"2026-11-17"}""").RootElement.Clone());

        Assert.False(SyncPayloadValidator.Validate(pastEvent, TestNow).IsValid);
        Assert.False(SyncPayloadValidator.Validate(futureEvent, TestNow).IsValid);
    }

    [Fact]
    public void Far_past_and_future_attention_alert_started_at_are_rejected()
    {
        var past = Validate(
            SyncEventType.AttentionAlert,
            $$"""{"kind":"distracted","localDate":"2026-11-17","startedAtUtc":"{{TestNow.AddDays(-10):O}}","durationSeconds":300}""");
        var future = Validate(
            SyncEventType.AttentionAlert,
            $$"""{"kind":"distracted","localDate":"2026-11-17","startedAtUtc":"{{TestNow.AddMinutes(10):O}}","durationSeconds":300}""");

        Assert.False(past.IsValid);
        Assert.False(future.IsValid);
    }

    private static SyncValidationResult Validate(
        SyncEventType type,
        string payloadJson,
        string clientEventId = "event-1") =>
        SyncPayloadValidator.Validate(Event(type, payloadJson, clientEventId), TestNow);

    private static SyncEventDto Event(
        SyncEventType type,
        string payloadJson,
        string clientEventId = "event-1") =>
        new(
            clientEventId,
            type,
            DateTimeOffset.Parse("2026-11-17T13:30:00Z"),
            JsonDocument.Parse(payloadJson).RootElement.Clone());
}
