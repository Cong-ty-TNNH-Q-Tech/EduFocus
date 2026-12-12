using System.Diagnostics;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.Core;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Push;

namespace EduFocus.Parent.App.Views;

public partial class OverviewPage : ContentPage
{
    private static readonly TimeSpan AutoReloadCooldown = TimeSpan.FromSeconds(15);

    private readonly OverviewViewModel _viewModel;
    private readonly PushEventHub _pushEvents;
    private readonly AppState _appState;
    private DateTimeOffset _lastAutoLoadUtc;
    private Guid? _lastAutoLoadedFamilyId;
    private int _navigating;

    public OverviewPage()
    {
        InitializeComponent();
        _viewModel = ServiceHelper.GetService<OverviewViewModel>();
        _pushEvents = ServiceHelper.GetService<PushEventHub>();
        _appState = ServiceHelper.GetService<AppState>();
        BindingContext = _viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _pushEvents.Received += OnPushReceived;

        var now = DateTimeOffset.UtcNow;
        var currentFamily = _appState.IsLinked ? _appState.FamilyId : null;
        if (_lastAutoLoadedFamilyId != currentFamily
            || _viewModel.HasError
            || (!_viewModel.HasSummary && !_viewModel.ShowEmptyState)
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
        base.OnDisappearing();
    }

    private void OnPushReceived(PushNotificationPayload payload) =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            _lastAutoLoadUtc = DateTimeOffset.UtcNow;
            _ = _viewModel.LoadAsync();
        });

    private async void OnNotificationsBellTapped(object? sender, TappedEventArgs e)
    {
        if (Shell.Current is null || Interlocked.CompareExchange(ref _navigating, 1, 0) != 0)
            return;

        try
        {
            await Shell.Current.GoToAsync("notifications");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Overview notifications navigation failed: {ex.GetType().Name}");
        }
        finally
        {
            Interlocked.Exchange(ref _navigating, 0);
        }
    }
}
