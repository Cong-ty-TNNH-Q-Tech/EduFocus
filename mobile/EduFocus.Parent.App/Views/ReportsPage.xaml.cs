using System.Diagnostics;
using System.Globalization;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Push;

namespace EduFocus.Parent.App.Views;

public partial class ReportsPage : ContentPage, IQueryAttributable
{
    private static readonly TimeSpan AutoReloadCooldown = TimeSpan.FromSeconds(15);

    private readonly ReportsViewModel _viewModel;
    private readonly PushEventHub _pushEvents;
    private readonly EduFocus.Parent.Core.AppState _appState;
    private DateOnly? _pendingDate;
    private DateTimeOffset _lastAutoLoadUtc;
    private Guid? _lastAutoLoadedFamilyId;
    private bool _navigating;

    public ReportsPage()
    {
        InitializeComponent();
        _viewModel = ServiceHelper.GetService<ReportsViewModel>();
        _pushEvents = ServiceHelper.GetService<PushEventHub>();
        _appState = ServiceHelper.GetService<EduFocus.Parent.Core.AppState>();
        BindingContext = _viewModel;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("date", out var value)
            && DateOnly.TryParseExact(
                value?.ToString(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var date))
        {
            _pendingDate = date;
            if (IsLoaded)
                _ = LoadPendingAsync();
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _pushEvents.Received += OnPushReceived;
        _ = LoadPendingAsync();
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

    private Task LoadPendingAsync()
    {
        var date = _pendingDate;
        _pendingDate = null;
        var now = DateTimeOffset.UtcNow;
        var currentFamily = _appState.IsLinked ? _appState.FamilyId : null;
        if (date is null
            && _lastAutoLoadedFamilyId == currentFamily
            && !_viewModel.HasError
            && (_viewModel.HasDays || _viewModel.ShowEmptyState)
            && now - _lastAutoLoadUtc < AutoReloadCooldown)
        {
            return Task.CompletedTask;
        }

        _lastAutoLoadedFamilyId = currentFamily;
        _lastAutoLoadUtc = now;
        return _viewModel.LoadAsync(date);
    }

    private void OnDayTapped(object? sender, TappedEventArgs e)
    {
        if (sender is BindableObject { BindingContext: ReportDayItem item })
            _viewModel.SelectCommand.Execute(item);
    }

    private async void OnSessionTapped(object? sender, TappedEventArgs e)
    {
        if (_navigating
            || sender is not BindableObject { BindingContext: RecentSessionItem item })
        {
            return;
        }

        _navigating = true;
        try
        {
            await Shell.Current.GoToAsync($"session-report?sessionId={item.SessionId:D}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Session report navigation failed: {ex.GetType().Name}");
        }
        finally
        {
            _navigating = false;
        }
    }
}
