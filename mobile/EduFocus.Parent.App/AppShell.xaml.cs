using System.Diagnostics;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.Core;
using EduFocus.Parent.Core.Billing;
using EduFocus.Parent.Core.Pairing;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Push;
using EduFocus.Parent.Core.Snapshots;

namespace EduFocus.Parent.App;

public partial class AppShell : Shell
{
    private bool _initialized;
    private bool _initializing;
    private bool _eventsSubscribed;
    private bool _isDestroyed;

    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute("privacy", typeof(Views.PrivacyPage));
        Routing.RegisterRoute("session-report", typeof(Views.SessionReportPage));
        Routing.RegisterRoute("paywall", typeof(Views.SubscriptionPaywallPage));
        Routing.RegisterRoute("live-snapshot", typeof(Views.LiveSnapshotModalPage));
        Routing.RegisterRoute("notifications", typeof(Views.NotificationsPage));
        Routing.RegisterRoute("notification-preferences", typeof(Views.NotificationPreferencesPage));
        Routing.RegisterRoute("quiet-hours-onboarding", typeof(Views.QuietHoursOnboardingPage));
    }

    internal void Cleanup()
    {
        _isDestroyed = true;
        UnsubscribeGlobalEvents();
    }

    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        if (args.NewHandler is null)
        {
            UnsubscribeGlobalEvents();
        }

        base.OnHandlerChanging(args);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_isDestroyed)
            return;

        if (_initialized)
        {
            SubscribeGlobalEvents();
            return;
        }

        if (_initializing)
            return;

        _initializing = true;

        var linked = false;
        try
        {
            linked = await ServiceHelper.GetService<LinkStateRestorer>().RestoreAsync();
            _ = ServiceHelper.GetService<IPairingService>().RetryPendingRevokeAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Startup restore failed: {ex.GetType().Name}");
        }

        // Subscriptions must happen even when restore fails, otherwise deep
        // links and notification taps stay dead for the rest of the session.
        try
        {
            SubscribeGlobalEvents();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Startup subscriptions failed: {ex.GetType().Name}");
        }
        finally
        {
            _initializing = false;
            _initialized = true;
        }

        if (_isDestroyed)
            return;

        try
        {
            if (!linked)
            {
                await GoToAsync("//welcome", animate: false);
                PushTapRouter.ConsumePending();
            }
            else
            {
                _ = ServiceHelper.GetService<PushCoordinator>().SyncEndpointAsync();
                _ = ServiceHelper.GetService<ILiveSnapshotService>().EnsureDeviceSnapshotKeyRegisteredAsync();

                var subscriptionStore = ServiceHelper.GetService<SubscriptionStateStore>();
                try
                {
                    await subscriptionStore.RefreshAsync();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Initial subscription check failed: {ex.GetType().Name}");
                }

                var settings = ServiceHelper.GetService<EduFocus.Parent.Core.Settings.ParentSettingsStore>();
                if (!settings.QuietHoursOnboardingDone)
                {
                    PushTapRouter.ConsumePending();
                    await GoToAsync("quiet-hours-onboarding", animate: false);
                }
                else if (subscriptionStore.IsPaywallRequired)
                {
                    PushTapRouter.ConsumePending();
                    await GoToAsync("paywall", animate: false);
                }
                else if (PushTapRouter.ConsumePending() is { } route)
                {
                    await NavigatePushRouteAsync(route);
                }
                else
                {
                    await ServiceHelper.GetService<OverviewViewModel>().LoadAsync();
                }
            }

            if (PairingDeepLink.ConsumePending() is { } pending)
                await OpenPairingAsync(pending);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Startup routing failed: {ex.GetType().Name}");
        }
    }

    private void SubscribeGlobalEvents()
    {
        if (_eventsSubscribed || _isDestroyed)
            return;

        PairingDeepLink.Received += OnDeepLinkReceived;
        PushTapRouter.Tapped += OnPushTapped;
        ServiceHelper.GetService<SessionExpiryService>().Expired += OnSessionExpired;
        _eventsSubscribed = true;
    }

    private void UnsubscribeGlobalEvents()
    {
        if (!_eventsSubscribed)
            return;

        _eventsSubscribed = false;
        PairingDeepLink.Received -= OnDeepLinkReceived;
        PushTapRouter.Tapped -= OnPushTapped;
        try
        {
            ServiceHelper.GetService<SessionExpiryService>().Expired -= OnSessionExpired;
        }
        catch
        {
        }
    }

    private void OnDeepLinkReceived(string uri) =>
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (!_initialized || _isDestroyed || Handler is null)
                return;

            try
            {
                PairingDeepLink.ConsumePending();
                await OpenPairingAsync(uri);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Deep link routing failed: {ex.GetType().Name}");
            }
        });

    private void OnPushTapped(string route) =>
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (!_initialized || _isDestroyed || Handler is null)
                return;

            try
            {
                var state = ServiceHelper.GetService<AppState>();
                if (!state.IsLinked)
                    return;

                PushTapRouter.ConsumePending();
                if (ServiceHelper.GetService<SubscriptionStateStore>().IsPaywallRequired)
                    return;

                await NavigatePushRouteAsync(route);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Push routing failed: {ex.GetType().Name}");
            }
        });

    private async Task NavigatePushRouteAsync(string rawRoute)
    {
        var normalized = rawRoute.StartsWith("//notifications", StringComparison.Ordinal)
            ? rawRoute[2..]
            : rawRoute;

        if (CurrentPage is Views.NotificationsPage currentNotificationsPage
            && (string.Equals(normalized, "notifications", StringComparison.Ordinal)
                || normalized.StartsWith("notifications?", StringComparison.Ordinal)))
        {
            var queryIndex = normalized.IndexOf('?');
            if (queryIndex >= 0)
            {
                var query = ParseQueryString(normalized[(queryIndex + 1)..]);
                currentNotificationsPage.ApplyQueryAttributes(query);
            }

            _ = ServiceHelper.GetService<NotificationsViewModel>().LoadAsync();
            return;
        }

        await GoToAsync(normalized, animate: false);
    }

    private static Dictionary<string, object> ParseQueryString(string rawQuery)
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var pair in rawQuery.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equalsIndex = pair.IndexOf('=');
            if (equalsIndex <= 0)
                continue;

            var key = Uri.UnescapeDataString(pair[..equalsIndex]);
            var value = Uri.UnescapeDataString(pair[(equalsIndex + 1)..]);
            result[key] = value;
        }

        return result;
    }

    private void OnSessionExpired() =>
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (_isDestroyed || Handler is null)
                return;

            try
            {
                ServiceHelper.GetService<LiveSnapshotViewModel>().ResetAllState();
                ServiceHelper.GetService<NotificationBadgeService>().Reset();
                _ = ServiceHelper.GetService<ISnapshotKeyStore>().ClearAsync();
                ServiceHelper.GetService<PushNotificationDedupe>().Clear();
                PushNotificationPresenter.ClearAlertNotifications();
                ServiceHelper.GetService<SubscriptionStateStore>().Clear();
                ServiceHelper.GetService<PushCoordinator>().OnUnlinked();
                await GoToAsync("//welcome", animate: false);
                await DisplayAlertAsync(
                    "Phiên ghép nối đã hết",
                    "Mã truy cập cloud không còn hiệu lực. Vui lòng ghép nối lại với máy tính để tiếp tục.",
                    "OK");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Session expiry routing failed: {ex.GetType().Name}");
            }
        });

    private Task OpenPairingAsync(string uri) =>
        GoToAsync($"//pairing?data={Uri.EscapeDataString(uri)}", animate: false);
}
