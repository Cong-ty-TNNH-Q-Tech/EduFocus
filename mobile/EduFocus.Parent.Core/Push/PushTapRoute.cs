using System.Globalization;

namespace EduFocus.Parent.Core.Push;

/// <summary>
/// Maps a tapped notification to a Shell route: summary/attention/blocked
/// attempts open the daily report (with the local date when present),
/// protection/security/activity/session-report open the Notification Center route.
/// </summary>
public static class PushTapRoute
{
    public static bool TryCreate(string? typeKey, string? localDate, out string? route) =>
        TryCreate(typeKey, localDate, notificationId: null, out route);

    public static bool TryCreate(
        string? typeKey,
        string? localDate,
        string? notificationId,
        out string? route)
    {
        route = null;
        if (!PushNotificationPayloadParser.TryParseType(typeKey, out var type))
            return false;

        DateOnly? date = null;
        if (!string.IsNullOrWhiteSpace(localDate)
            && DateOnly.TryParseExact(
                localDate.Trim(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsedDate))
        {
            date = parsedDate;
        }

        route = type switch
        {
            PushNotificationType.DailySummary
                or PushNotificationType.AttentionAlert
                or PushNotificationType.BlockedAttempt
                => date is { } value
                    ? $"//reports?date={value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}"
                    : "//reports",
            PushNotificationType.ProtectionOff
                or PushNotificationType.SecurityAlert
                or PushNotificationType.ActivityAlert
                => "notifications",
            PushNotificationType.SessionActivityReport
                => Guid.TryParse(notificationId, out var notificationGuid)
                    ? $"notifications?notification={notificationGuid:D}"
                    : "notifications",
            PushNotificationType.SubscriptionUpdated
                => "//settings",
            PushNotificationType.CommandCompleted
                => "//remote",
            _ => null,
        };

        return route is not null;
    }
}
