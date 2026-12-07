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
    private Guid? _pendingNotificationId;

    public NotificationsPage()
    {
        InitializeComponent();
        _viewModel = ServiceHelper.GetService<NotificationsViewModel>();
        _pushEvents = ServiceHelper.GetService<PushEventHub>();
        _session = ServiceHelper.GetService<SessionExpiryService>();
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

    private void OnNotificationTapped(object? sender, TappedEventArgs e)
    {
        if (sender is BindableObject { BindingContext: NotificationItem item }
            && item.CanOpenReport
            && item.ReferenceId is { } referenceId)
        {
            _ = Shell.Current.GoToAsync($"session-report?reportId={referenceId:D}");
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
            await _session.HandleUnauthorizedAsync();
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
