using EduFocus.Parent.Core.Push;

namespace EduFocus.Parent.Tests.Push;

public sealed class PushNotificationPayloadTests
{
    private const string NotificationId = "0f4a8f0e-6a70-4b03-b86a-6f2d6a12f3b8";

    [Theory]
    [InlineData("daily_summary", PushNotificationType.DailySummary)]
    [InlineData("attention_alert", PushNotificationType.AttentionAlert)]
    [InlineData("protection_off", PushNotificationType.ProtectionOff)]
    [InlineData("security_alert", PushNotificationType.SecurityAlert)]
    [InlineData("blocked_attempt", PushNotificationType.BlockedAttempt)]
    [InlineData("activity_alert", PushNotificationType.ActivityAlert)]
    [InlineData("session_activity_report", PushNotificationType.SessionActivityReport)]
    public void Parses_all_backend_types(string rawType, PushNotificationType expected)
    {
        var parsed = PushNotificationPayloadParser.TryParse(
            Data(rawType, "2026-11-17", NotificationId),
            out var payload);

        Assert.True(parsed);
        Assert.NotNull(payload);
        Assert.Equal(expected, payload!.Type);
        Assert.Equal(rawType, payload.TypeKey);
        Assert.Equal(new DateOnly(2026, 11, 17), payload.LocalDate);
        Assert.Equal($"{rawType}:{NotificationId}", payload.DedupeKey);
        Assert.Equal(NotificationId, payload.NotificationId);
    }

    [Fact]
    public void Accepts_uppercase_type_keys()
    {
        var parsed = PushNotificationPayloadParser.TryParse(
            Data("Daily_Summary", null, null),
            out var payload);

        Assert.True(parsed);
        Assert.Equal(PushNotificationType.DailySummary, payload!.Type);
    }

    [Fact]
    public void Rejects_unknown_or_missing_type()
    {
        Assert.False(PushNotificationPayloadParser.TryParse(
            Data("app_installed", "2026-11-17", NotificationId),
            out var unknown));
        Assert.Null(unknown);

        Assert.False(PushNotificationPayloadParser.TryParse(
            new Dictionary<string, string> { ["date"] = "2026-11-17" },
            out var missing));
        Assert.Null(missing);

        Assert.False(PushNotificationPayloadParser.TryParse(null, out var none));
        Assert.Null(none);
    }

    [Fact]
    public void Invalid_date_is_dropped_but_notification_is_kept()
    {
        var parsed = PushNotificationPayloadParser.TryParse(
            Data("daily_summary", "17/11/2026", NotificationId),
            out var payload);

        Assert.True(parsed);
        Assert.Null(payload!.LocalDate);
        Assert.Equal($"daily_summary:{NotificationId}", payload.DedupeKey);
    }

    [Fact]
    public void Missing_notification_id_falls_back_to_type_and_date()
    {
        var parsed = PushNotificationPayloadParser.TryParse(
            Data("protection_off", "2026-11-17", null),
            out var payload);

        Assert.True(parsed);
        Assert.Equal("protection_off:2026-11-17", payload!.DedupeKey);
    }

    [Fact]
    public void Unsafe_notification_id_falls_back_to_date()
    {
        foreach (var unsafeId in new[] { "abc|def", "abc\ndef", "abc\u0007def", new string('x', 65) })
        {
            var parsed = PushNotificationPayloadParser.TryParse(
                Data("security_alert", "2026-11-17", unsafeId),
                out var payload);

            Assert.True(parsed);
            Assert.Equal("security_alert:2026-11-17", payload!.DedupeKey);
        }
    }

    [Fact]
    public void Parses_whitelisted_attention_reason_and_drops_unknown_reason()
    {
        var validData = Data("attention_alert", "2026-11-17", NotificationId);
        validData["reason"] = "frequent_yawning";

        Assert.True(PushNotificationPayloadParser.TryParse(validData, out var parsedValid));
        Assert.Equal("frequent_yawning", parsedValid!.Reason);

        var unknownData = Data("attention_alert", "2026-11-17", NotificationId);
        unknownData["reason"] = "injected_free_text";

        Assert.True(PushNotificationPayloadParser.TryParse(unknownData, out var parsedUnknown));
        Assert.Null(parsedUnknown!.Reason);
    }

    [Fact]
    public void Command_completed_uses_command_id_for_dedupe_key_so_consecutive_commands_do_not_collide()
    {
        var cmd1 = Guid.NewGuid();
        var cmd2 = Guid.NewGuid();

        Assert.True(PushNotificationPayloadParser.TryParse(
            new Dictionary<string, string>
            {
                ["type"] = "command_completed",
                ["commandId"] = cmd1.ToString("D"),
            },
            out var p1));
        Assert.True(PushNotificationPayloadParser.TryParse(
            new Dictionary<string, string>
            {
                ["type"] = "command_completed",
                ["commandId"] = cmd2.ToString("D"),
            },
            out var p2));

        Assert.Equal(PushNotificationType.CommandCompleted, p1!.Type);
        Assert.Equal(cmd1, p1.CommandId);
        Assert.NotEqual(p1.DedupeKey, p2!.DedupeKey);
        Assert.True(p1.IsControlSignal);

        Assert.True(PushNotificationPayloadParser.TryParse(
            new Dictionary<string, string> { ["type"] = "subscription_updated" },
            out var subPayload));
        Assert.True(subPayload!.IsControlSignal);

        Assert.True(PushNotificationPayloadParser.TryParse(
            Data("attention_alert", "2026-11-17", NotificationId),
            out var alertPayload));
        Assert.False(alertPayload!.IsControlSignal);
    }

    private static Dictionary<string, string> Data(string? type, string? date, string? notificationId)
    {
        var data = new Dictionary<string, string>();
        if (type is not null)
            data["type"] = type;
        if (date is not null)
            data["date"] = date;
        if (notificationId is not null)
            data["notificationId"] = notificationId;
        return data;
    }
}
