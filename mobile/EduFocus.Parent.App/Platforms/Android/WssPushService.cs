using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.Core.Push;
using Application = Android.App.Application;
using Debug = System.Diagnostics.Debug;

namespace EduFocus.Parent.App;

[Service(
    Exported = false,
    ForegroundServiceType = ForegroundService.TypeRemoteMessaging)]
public sealed class WssPushService : Service
{
    public const string ActionRestart = "edufocus.action.WSS_RESTART";
    private const string ChannelId = "edufocus_connection";
    private const int NotificationId = 41001;

    private static readonly object ServiceGate = new();
    private static readonly PushStreamLifecycleCoordinator Coordinator = CreateCoordinator();
    private static WssPushService? _activeInstance;
    private static bool _startPending;
    private static bool _stopPending;

    public static event Action? StateChanged;

    public static bool IsRunning => Coordinator.IsRunning;

    public static void Start(bool restart = false)
    {
        lock (ServiceGate)
        {
            _stopPending = false;
            if (!restart && (IsRunning || _startPending))
            {
                return;
            }

            _startPending = true;
        }

        try
        {
            var context = Application.Context;
            var intent = new Intent(context, typeof(WssPushService));
            if (restart)
            {
                intent.SetAction(ActionRestart);
            }

            if (OperatingSystem.IsAndroidVersionAtLeast(26))
            {
                context.StartForegroundService(intent);
            }
            else
            {
                context.StartService(intent);
            }
        }
        catch (Exception exception)
        {
            lock (ServiceGate)
            {
                _startPending = false;
            }

            Debug.WriteLine($"Push stream service start failed: {exception.GetType().Name}");
        }
    }

    public static void Stop()
    {
        lock (ServiceGate)
        {
            if (_startPending)
            {
                // StartForegroundService was already sent to Android; defer the stop
                // until OnStartCommand promotes to foreground so Android 8+ never throws
                // ForegroundServiceDidNotStartInTimeException (#167).
                _stopPending = true;
                return;
            }

            _stopPending = false;
            _activeInstance = null;
            _ = Coordinator.StopAsync();
        }

        try
        {
            Application.Context.StopService(new Intent(
                Application.Context,
                typeof(WssPushService)));
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"Push stream service stop failed: {exception.GetType().Name}");
        }
    }

    public override StartCommandResult OnStartCommand(
        Intent? intent,
        StartCommandFlags flags,
        int startId)
    {
        try
        {
            EnsureChannel();
            var notification = BuildNotification();
            if (OperatingSystem.IsAndroidVersionAtLeast(34))
            {
                StartForeground(
                    NotificationId,
                    notification,
                    ForegroundService.TypeRemoteMessaging);
            }
            else
            {
                StartForeground(NotificationId, notification);
            }
        }
        catch (Exception exception)
        {
            lock (ServiceGate)
            {
                _startPending = false;
                _stopPending = false;
            }

            Debug.WriteLine($"Push stream service foreground failed: {exception.GetType().Name}");
            _ = Coordinator.StopAsync();
            StopSelf(startId);
            return StartCommandResult.NotSticky;
        }

        bool shouldStopImmediately;
        var restartRequested = string.Equals(intent?.Action, ActionRestart, StringComparison.Ordinal);
        lock (ServiceGate)
        {
            shouldStopImmediately = _stopPending;
            _startPending = false;
            _stopPending = false;

            if (shouldStopImmediately)
            {
                if (ReferenceEquals(_activeInstance, this))
                    _activeInstance = null;
                _ = Coordinator.StopAsync();
            }
            else
            {
                _activeInstance = this;
                _ = Coordinator.StartAsync(restartRequested, startId, owner: this);
            }
        }

        if (shouldStopImmediately)
        {
            StopForeground(StopForegroundFlags.Remove);
            StopSelf(startId);
            return StartCommandResult.NotSticky;
        }

        return StartCommandResult.Sticky;
    }

    public override void OnDestroy()
    {
        lock (ServiceGate)
        {
            var wasActive = ReferenceEquals(_activeInstance, this);
            if (wasActive)
            {
                _activeInstance = null;
            }

            // Do not clear _startPending when a fresh StartForegroundService intent
            // is already queued, and scope teardown strictly to this Service instance
            // so OnDestroy cannot race a sticky restart (#178).
            if (wasActive && !_startPending)
            {
                _stopPending = false;
                _ = Coordinator.StopAsync(owner: this);
            }
        }

        StopForeground(StopForegroundFlags.Remove);
        base.OnDestroy();
    }

    public override IBinder? OnBind(Intent? intent) => null;

    private static PushStreamLifecycleCoordinator CreateCoordinator()
    {
        var coordinator = new PushStreamLifecycleCoordinator(
            RunClientLoopAsync,
            onUnexpectedStop: (startId, owner) =>
            {
                WssPushService? active;
                lock (ServiceGate)
                {
                    active = _activeInstance;
                }

                if (owner is WssPushService ownerService && ReferenceEquals(active, ownerService))
                {
                    ownerService.TryStopSelf(startId);
                }
            });
        coordinator.StateChanged += () => StateChanged?.Invoke();
        return coordinator;
    }

    private static async Task RunClientLoopAsync(CancellationToken cancellationToken)
    {
        var client = ServiceHelper.GetService<IPushStreamClient>();
        var handler = ServiceHelper.GetService<PushMessageHandler>();
        await client.RunAsync(handler.Handle, cancellationToken);
    }

    private void TryStopSelf(int startId)
    {
        try
        {
            StopSelf(startId);
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"Push stream StopSelf failed: {exception.GetType().Name}");
        }
    }

    private void EnsureChannel()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            return;
        }

        var manager = (NotificationManager?)GetSystemService(NotificationService);
        if (manager is null)
        {
            return;
        }

        var channel = new NotificationChannel(
            ChannelId,
            "Kết nối thông báo",
            NotificationImportance.Low)
        {
            Description = "Duy trì kết nối nhận thông báo từ máy tính.",
        };
        channel.SetShowBadge(false);
        manager.CreateNotificationChannel(channel);
    }

    private Notification BuildNotification()
    {
        var launchIntent = new Intent(this, typeof(MainActivity));
        launchIntent.SetFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        var pendingIntent = PendingIntent.GetActivity(
            this,
            0,
            launchIntent,
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);

        var builder = new Notification.Builder(this, ChannelId)
            .SetContentTitle("EduFocus đang nhận thông báo")
            .SetContentText("Đang duy trì kết nối để nhận cảnh báo từ máy tính.")
            .SetSmallIcon(Resource.Drawable.icon_bell)
            .SetContentIntent(pendingIntent)
            .SetOngoing(true)
            .SetCategory(Notification.CategoryService)
            .SetShowWhen(false);

        if (OperatingSystem.IsAndroidVersionAtLeast(31))
        {
            builder.SetForegroundServiceBehavior(
                (int)NotificationForegroundService.Immediate);
        }

        return builder.Build();
    }
}
