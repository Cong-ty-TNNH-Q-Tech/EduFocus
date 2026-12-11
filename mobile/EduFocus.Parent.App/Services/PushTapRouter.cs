using EduFocus.Parent.Core.Push;

namespace EduFocus.Parent.App.Services;

/// <summary>
/// Receives the notification tap intent from MainActivity and hands the target
/// route to AppShell. Always stages the pending route until a live, attached
/// AppShell consumes it so recreation after Back-button exit never drops taps (#167).
/// </summary>
public static class PushTapRouter
{
    public const string TypeExtra = "edufocus.push.type";
    public const string DateExtra = "edufocus.push.date";
    public const string NotificationIdExtra = "edufocus.push.notificationId";

    private static string? _pending;

    public static event Action<string>? Tapped;

    public static void Handle(string? typeKey, string? localDate, string? notificationId = null)
    {
        if (!PushTapRoute.TryCreate(typeKey, localDate, notificationId, out var route) || route is null)
            return;

        _pending = route;
        if (Tapped is not null)
        {
            MainThread.BeginInvokeOnMainThread(() => Tapped?.Invoke(route));
        }
    }

    public static string? ConsumePending()
    {
        var route = _pending;
        _pending = null;
        return route;
    }
}
