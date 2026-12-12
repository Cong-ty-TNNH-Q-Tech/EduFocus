using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.Core;
using EduFocus.Parent.Core.Billing;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Push;

namespace EduFocus.Parent.App.Views;

public partial class RemoteControlPage : ContentPage
{
    private static readonly TimeSpan AutoReloadCooldown = TimeSpan.FromSeconds(15);

    private readonly RemoteControlViewModel _viewModel;
    private readonly PushEventHub _pushEvents;
    private readonly SubscriptionStateStore _subscriptionStore;
    private readonly AppState _appState;
    private DateTimeOffset _lastAutoLoadUtc;
    private Guid? _lastAutoLoadedFamilyId;
    private int _navigating;

    public RemoteControlPage()
    {
        InitializeComponent();
        _viewModel = ServiceHelper.GetService<RemoteControlViewModel>();
        _pushEvents = ServiceHelper.GetService<PushEventHub>();
        _subscriptionStore = ServiceHelper.GetService<SubscriptionStateStore>();
        _appState = ServiceHelper.GetService<AppState>();
        BindingContext = _viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _pushEvents.Received += OnPushReceived;
        _viewModel.LiveSnapshotRequested += OnLiveSnapshotRequested;

        var now = DateTimeOffset.UtcNow;
        var currentFamily = _appState.IsLinked ? _appState.FamilyId : null;
        if (_lastAutoLoadedFamilyId != currentFamily
            || _viewModel.HasError
            || !_viewModel.HasProtectionCard
            || now - _lastAutoLoadUtc >= AutoReloadCooldown)
        {
            _lastAutoLoadedFamilyId = currentFamily;
            _lastAutoLoadUtc = now;
            _ = _viewModel.LoadAsync();
        }
    }

    protected override void OnDisappearing()
    {
        _pushEvents.Received -= OnPushReceived;
        _viewModel.LiveSnapshotRequested -= OnLiveSnapshotRequested;
        base.OnDisappearing();
    }

    private void OnPushReceived(PushNotificationPayload payload) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            _lastAutoLoadUtc = DateTimeOffset.UtcNow;
            _ = _viewModel.LoadAsync();
        });

    private void OnLiveSnapshotRequested(Guid deviceId, string desktopName) =>
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (Shell.Current is null || Interlocked.CompareExchange(ref _navigating, 1, 0) != 0)
                return;

            try
            {
                if (_subscriptionStore.CurrentStatus is not null
                    && !_subscriptionStore.HasEntitlement(EntitlementCodes.LiveSnapshot))
                {
                    await Shell.Current.GoToAsync("paywall");
                    return;
                }

                var encodedName = Uri.EscapeDataString(desktopName ?? string.Empty);
                await Shell.Current.GoToAsync($"live-snapshot?deviceId={deviceId:D}&name={encodedName}");
            }
            finally
            {
                Interlocked.Exchange(ref _navigating, 0);
            }
        });
}
