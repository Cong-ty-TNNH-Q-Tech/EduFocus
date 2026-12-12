using System.Globalization;

namespace EduFocus.Parent.Core.Push;

public enum PushNotificationType
{
    DailySummary,
    AttentionAlert,
    ProtectionOff,
    SecurityAlert,
    BlockedAttempt,
    ActivityAlert,
    SessionActivityReport,
    SubscriptionUpdated,
    CommandCompleted,
}

public sealed record PushNotificationPayload(
    PushNotificationType Type,
    string TypeKey,
    DateOnly? LocalDate,
    string DedupeKey,
    string? NotificationId = null,
    string? Reason = null,
    Guid? CommandId = null)
{
    public bool IsControlSignal =>
        Type is PushNotificationType.CommandCompleted or PushNotificationType.SubscriptionUpdated;
}

/// <summary>
/// Parses push messages delivered over the primary WSS stream or optional Web Push
/// fallback whose decoded JSON has the keys in <c>PushRules.BuildPushData</c>:
/// type, date (yyyy-MM-dd) and notificationId. Anything else (unknown type,
/// control characters) is dropped before it can reach a notification or a log.
/// </summary>
public static class PushNotificationPayloadParser
{
    public const string TypeKeyName = "type";
    public const string DateKeyName = "date";
    public const string NotificationIdKeyName = "notificationId";
    public const string ReasonKeyName = "reason";
    public const string CommandIdKeyName = "commandId";
    private const int MaxNotificationIdLength = 64;

    public static bool TryParse(
        IReadOnlyDictionary<string, string>? data,
        out PushNotificationPayload? payload)
    {
        payload = null;
        if (data is null || !data.TryGetValue(TypeKeyName, out var rawType))
            return false;

        if (!TryParseType(rawType, out var type))
            return false;

        DateOnly? localDate = null;
        if (data.TryGetValue(DateKeyName, out var rawDate)
            && DateOnly.TryParseExact(
                rawDate?.Trim(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsedDate))
        {
            localDate = parsedDate;
        }

        var notificationId = NormalizeNotificationId(
            data.TryGetValue(NotificationIdKeyName, out var rawId) ? rawId : null);
        var reason = NormalizeReason(
            data.TryGetValue(ReasonKeyName, out var rawReason) ? rawReason : null);
        Guid? commandId = data.TryGetValue(CommandIdKeyName, out var rawCommandId)
            && Guid.TryParse(rawCommandId?.Trim(), out var parsedCommandId)
            && parsedCommandId != Guid.Empty
                ? parsedCommandId
                : null;
        var dedupeSuffix = notificationId
            ?? commandId?.ToString("D")
            ?? localDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            ?? "unknown";
        var dedupeKey = $"{TypeKeyOf(type)}:{dedupeSuffix}";

        payload = new PushNotificationPayload(
            type,
            TypeKeyOf(type),
            localDate,
            dedupeKey,
            notificationId,
            reason,
            commandId);
        return true;
    }

    public static bool TryParseType(string? value, out PushNotificationType type)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "daily_summary":
                type = PushNotificationType.DailySummary;
                return true;
            case "attention_alert":
                type = PushNotificationType.AttentionAlert;
                return true;
            case "protection_off":
                type = PushNotificationType.ProtectionOff;
                return true;
            case "security_alert":
                type = PushNotificationType.SecurityAlert;
                return true;
            case "blocked_attempt":
                type = PushNotificationType.BlockedAttempt;
                return true;
            case "activity_alert":
                type = PushNotificationType.ActivityAlert;
                return true;
            case "session_activity_report":
                type = PushNotificationType.SessionActivityReport;
                return true;
            case "subscription_updated":
                type = PushNotificationType.SubscriptionUpdated;
                return true;
            case "command_completed":
                type = PushNotificationType.CommandCompleted;
                return true;
            default:
                type = default;
                return false;
        }
    }

    public static string TypeKeyOf(PushNotificationType type) => type switch
    {
        PushNotificationType.DailySummary => "daily_summary",
        PushNotificationType.AttentionAlert => "attention_alert",
        PushNotificationType.ProtectionOff => "protection_off",
        PushNotificationType.SecurityAlert => "security_alert",
        PushNotificationType.BlockedAttempt => "blocked_attempt",
        PushNotificationType.ActivityAlert => "activity_alert",
        PushNotificationType.SessionActivityReport => "session_activity_report",
        PushNotificationType.SubscriptionUpdated => "subscription_updated",
        PushNotificationType.CommandCompleted => "command_completed",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    private static string? NormalizeNotificationId(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed)
            || trimmed.Length > MaxNotificationIdLength
            || trimmed.Any(ch => char.IsControl(ch) || ch is '|' or '\n'))
        {
            return null;
        }

        return trimmed;
    }

    private static string? NormalizeReason(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "frequent_yawning" => "frequent_yawning",
            "drowsy_eyes" => "drowsy_eyes",
            "gaze_off_screen" => "gaze_off_screen",
            _ => null,
        };
}
