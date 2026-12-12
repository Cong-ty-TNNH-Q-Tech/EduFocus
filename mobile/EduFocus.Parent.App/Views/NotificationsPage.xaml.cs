using System.Diagnostics;
using EduFocus.Cloud.Contracts.Notifications;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Push;
using EduFocus.Parent.Core.Services;

namespace EduFocus.Parent.App.Views;

public partial class NotificationsPage : ContentPage, IQueryAttributable
{
    private readonly NotificationsViewModel _viewModel;
    private readonly PushEventHub _pushEvents;
    private readonly SessionExpiryService _session;
    private readonly PushPermissionService _permission;
    private Guid? _pendingNotificationId;
    private bool _navigating;

    public NotificationsPage()
    {
        InitializeComponent();
        _viewModel = ServiceHelper.GetService<NotificationsViewModel>();
        _pushEvents = ServiceHelper.GetService<PushEventHub>();
        _session = ServiceHelper.GetService<SessionExpiryService>();
        _permission = ServiceHelper.GetService<PushPermissionService>();
        BindingContext = _viewModel;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("notification", out var value)
            && Guid.TryParse(value?.ToString(), out var notificationId))
        {
            _pendingNotificationId = notificationId;
            if (IsLoaded)
                _ = OpenPendingNotificationAsync();
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.ShowPushPermissionHint = !_permission.IsGranted;
        _pushEvents.Received += OnPushReceived;
        _ = _viewModel.LoadAsync();
        _ = OpenPendingNotificationAsync();
    }

    protected override void OnDisappearing()
    {
        _pushEvents.Received -= OnPushReceived;
        base.OnDisappearing();
    }

    private void OnPushReceived(PushNotificationPayload payload) =>
        MainThread.BeginInvokeOnMainThread(() => _ = _viewModel.LoadAsync());

    private async void OnBackClicked(object sender, EventArgs e)
    {
        if (_navigating)
            return;

        _navigating = true;
        try
        {
            if (Navigation.NavigationStack.Count > 1)
                await Shell.Current.GoToAsync("..");
            else
                await Shell.Current.GoToAsync("//overview");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Notifications back navigation failed: {ex.GetType().Name}");
        }
        finally
        {
            _navigating = false;
        }
    }

    private async void OnOpenPreferencesClicked(object sender, EventArgs e)
    {
        if (_navigating)
            return;

        _navigating = true;
        try
        {
            await Shell.Current.GoToAsync("notification-preferences");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Notification preferences navigation failed: {ex.GetType().Name}");
        }
        finally
        {
            _navigating = false;
        }
    }

    private async void OnNotificationTapped(object? sender, TappedEventArgs e)
    {
        if (_navigating
            || sender is not BindableObject { BindingContext: NotificationItem item }
            || !item.CanOpenReport
            || item.ReferenceId is not { } referenceId)
        {
            return;
        }

        _navigating = true;
        try
        {
            await Shell.Current.GoToAsync($"session-report?reportId={referenceId:D}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Notification report navigation failed: {ex.GetType().Name}");
        }
        finally
        {
            _navigating = false;
        }
    }

    private async Task OpenPendingNotificationAsync()
    {
        if (_pendingNotificationId is not { } notificationId)
            return;

        _pendingNotificationId = null;
        try
        {
            var data = ServiceHelper.GetService<IParentDataService>();
            var notification = await data.GetNotificationAsync(notificationId);
            if (notification.Category == NotificationKind.SessionActivityReport
                && notification.ReferenceId is { } referenceId)
            {
                await Shell.Current.GoToAsync($"session-report?reportId={referenceId:D}");
            }
        }
        catch (Exception ex) when (CloudErrors.IsUnauthorized(ex))
        {
            await _session.HandleUnauthorizedAsync(ex);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Notification detail routing failed: {ex.GetType().Name}");
            await DisplayAlertAsync(
                "Không mở được báo cáo",
                ex is CloudApiException { StatusCode: 404 }
                    ? "Thông báo này không còn tồn tại hoặc đã hết thời gian lưu."
                    : CloudErrors.Describe(ex),
                "OK");
        }
    }
}
