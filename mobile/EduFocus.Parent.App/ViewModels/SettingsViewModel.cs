using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.Core;
using EduFocus.Parent.Core.Billing;
using EduFocus.Parent.Core.Pairing;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Push;
using EduFocus.Parent.Core.Settings;
using EduFocus.Parent.Core.Snapshots;

namespace EduFocus.Parent.App.ViewModels;

public sealed partial class SettingsViewModel(
    IPairingService pairing,
    AppState appState,
    ParentSettingsStore settings,
    PushPermissionService permission,
    PushCoordinator coordinator,
    UnifiedPushManager unifiedPush,
    IFamilyAdminService admin,
    ParentDataCache cache,
    SessionExpiryService session,
    SubscriptionStateStore? subscriptionStore = null,
    LiveSnapshotViewModel? liveSnapshotViewModel = null,
    ISnapshotKeyStore? snapshotKeyStore = null,
    PushNotificationDedupe? pushDedupe = null) : ObservableObject
{
    [ObservableProperty] private bool _isLinked;
    [ObservableProperty] private bool _hasPendingRevoke;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _desktopName = string.Empty;
    [ObservableProperty] private string _deviceNameText = string.Empty;
    [ObservableProperty] private string _platformText = string.Empty;
    [ObservableProperty] private string _appVersionText = string.Empty;
    [ObservableProperty] private string _connectionStatusText = string.Empty;
    [ObservableProperty] private bool _notificationsEnabled;
    [ObservableProperty] private bool _pushDistributorReady;
    [ObservableProperty] private IReadOnlyList<SettingsDeviceItem> _devices = [];
    [ObservableProperty] private bool _hasDevices;
    [ObservableProperty] private string _devicesStatus = string.Empty;
    [ObservableProperty] private bool _isLoadingDevices;
    [ObservableProperty] private bool _isDeletingCloudData;
    [ObservableProperty] private string _subscriptionBadgeText = "Đang kiểm tra";
    [ObservableProperty] private string _subscriptionPlanText = "Chưa tải thông tin gói bản quyền.";
    [ObservableProperty] private string _subscriptionSchoolText = string.Empty;
    [ObservableProperty] private string _subscriptionExpiryText = string.Empty;

    public event EventHandler? Unlinked;

    private bool _subscribedWssState;

    private void EnsureWssStateSubscription()
    {
        if (_subscribedWssState)
            return;

        _subscribedWssState = true;
        WssPushService.StateChanged += OnWssStateChanged;
    }

    private void OnWssStateChanged() =>
        MainThread.BeginInvokeOnMainThread(() =>
        {
            PushDistributorReady = WssPushService.IsRunning
                || unifiedPush.GetAvailability() == UnifiedPushAvailability.Ready;
        });

    public bool IsNotBusy => !IsBusy;

    public bool ShowWelcomeHint => !IsLinked;

    public bool ShowEnableNotifications =>
        IsLinked && (!NotificationsEnabled || !PushDistributorReady);

    public string EnableNotificationsText => NotificationsEnabled && !PushDistributorReady
        ? "Kết nối lại thông báo"
        : "Bật thông báo";

    public bool HasDevicesStatus => DevicesStatus.Length > 0;

    public bool ShowEmptyDevices => !HasDevices && !IsLoadingDevices && !HasDevicesStatus;

    public bool HasSubscriptionSchool => SubscriptionSchoolText.Length > 0;

    public bool HasSubscriptionExpiry => SubscriptionExpiryText.Length > 0;

    public string NotificationStatusText
    {
        get
        {
            if (!NotificationsEnabled)
                return "Thông báo đang tắt. Ứng dụng vẫn xem được báo cáo khi mở.";

            return PushDistributorReady
                ? "Thông báo đang bật. Bạn sẽ nhận cảnh báo và báo cáo trên điện thoại."
                : "Quyền thông báo đã bật nhưng kết nối nền chưa chạy.";
        }
    }

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(IsNotBusy));

    partial void OnIsLinkedChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowWelcomeHint));
        OnPropertyChanged(nameof(ShowEnableNotifications));
    }

    partial void OnNotificationsEnabledChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEnableNotifications));
        OnPropertyChanged(nameof(EnableNotificationsText));
        OnPropertyChanged(nameof(NotificationStatusText));
    }

    partial void OnPushDistributorReadyChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEnableNotifications));
        OnPropertyChanged(nameof(EnableNotificationsText));
        OnPropertyChanged(nameof(NotificationStatusText));
    }

    partial void OnDevicesStatusChanged(string value)
    {
        OnPropertyChanged(nameof(HasDevicesStatus));
        OnPropertyChanged(nameof(ShowEmptyDevices));
    }

    partial void OnHasDevicesChanged(bool value) =>
        OnPropertyChanged(nameof(ShowEmptyDevices));

    partial void OnIsLoadingDevicesChanged(bool value) =>
        OnPropertyChanged(nameof(ShowEmptyDevices));

    partial void OnSubscriptionSchoolTextChanged(string value) =>
        OnPropertyChanged(nameof(HasSubscriptionSchool));

    partial void OnSubscriptionExpiryTextChanged(string value) =>
        OnPropertyChanged(nameof(HasSubscriptionExpiry));

    public void Refresh()
    {
        EnsureWssStateSubscription();
        IsLinked = appState.IsLinked;
        HasPendingRevoke = appState.HasPendingRevoke || settings.HasPendingRevoke;
        DesktopName = appState.DesktopName ?? settings.DesktopName ?? string.Empty;
        DeviceNameText = string.IsNullOrWhiteSpace(DeviceInfo.Current.Name)
            ? "Điện thoại phụ huynh"
            : DeviceInfo.Current.Name;
        PlatformText = $"{DeviceInfo.Current.Platform} {DeviceInfo.Current.VersionString}";
        AppVersionText = AppInfo.Current.VersionString;
        ConnectionStatusText = IsLinked
            ? "Đã kết nối cloud"
            : HasPendingRevoke
                ? "Đang chờ thu hồi liên kết trên máy chủ"
                : "Chưa ghép nối";
        NotificationsEnabled = permission.IsGranted;
        PushDistributorReady = WssPushService.IsRunning
            || unifiedPush.GetAvailability() == UnifiedPushAvailability.Ready;

        if (!IsLinked)
        {
            Devices = [];
            HasDevices = false;
            DevicesStatus = string.Empty;
            SubscriptionBadgeText = "Chưa ghép nối";
            SubscriptionPlanText = "Ghép nối với máy tính để xem gói bản quyền.";
            SubscriptionSchoolText = string.Empty;
            SubscriptionExpiryText = string.Empty;
        }
        else
        {
            ApplySubscriptionStatus(subscriptionStore?.CurrentStatus);
        }
    }

    public async Task LoadSubscriptionAsync()
    {
        if (!IsLinked || subscriptionStore is null)
            return;

        try
        {
            var status = await subscriptionStore.RefreshAsync();
            ApplySubscriptionStatus(status);
        }
        catch (Exception ex)
        {
            if (CloudErrors.IsUnauthorized(ex))
                await session.HandleUnauthorizedAsync(ex);
        }
    }

    private void ApplySubscriptionStatus(FamilySubscriptionStatusDto? status)
    {
        if (status is null)
        {
            SubscriptionBadgeText = "Đang đồng bộ";
            SubscriptionPlanText = "Chạm Quản lý gói để kiểm tra hoặc nhập mã nhà trường.";
            SubscriptionSchoolText = string.Empty;
            SubscriptionExpiryText = string.Empty;
            return;
        }

        SubscriptionBadgeText = status.Status switch
        {
            SubscriptionStatusCode.Trialing => "Đang dùng thử",
            SubscriptionStatusCode.Active => "Đang hoạt động",
            SubscriptionStatusCode.GracePeriod => "Ân hạn",
            _ => "Cần gia hạn"
        };
        SubscriptionPlanText = status.PlanDisplayNameVi;
        SubscriptionSchoolText = !string.IsNullOrWhiteSpace(status.SchoolOrganizationName)
            ? string.IsNullOrWhiteSpace(status.ClassLabel)
                ? $"Đơn vị: {status.SchoolOrganizationName}"
                : $"Đơn vị: {status.SchoolOrganizationName} · Lớp {status.ClassLabel}"
            : string.Empty;

        var zone = FamilyCalendar.Resolve(appState.TimeZone);
        SubscriptionExpiryText = status.CurrentPeriodEndUtc is { } endUtc
            ? $"Hiệu lực đến: {TimeZoneInfo.ConvertTime(endUtc, zone).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}"
            : string.Empty;
    }

    public async Task<bool> EnableNotificationsAsync(Page page)
    {
        var granted = await coordinator.EnableNotificationsAsync(
            page,
            promptSystemSettingsOnDenied: true);
        NotificationsEnabled = permission.IsGranted;
        PushDistributorReady = WssPushService.IsRunning
            || unifiedPush.GetAvailability() == UnifiedPushAvailability.Ready;
        return granted;
    }

    public async Task LoadDevicesAsync()
    {
        if (!IsLinked || IsLoadingDevices)
            return;

        IsLoadingDevices = true;
        DevicesStatus = string.Empty;
        try
        {
            var zone = FamilyCalendar.Resolve(appState.TimeZone);
            var devices = await admin.GetDevicesAsync();
            Devices = devices
                .Select(device => new SettingsDeviceItem(device, appState.DeviceId, zone))
                .ToList();
            HasDevices = Devices.Count > 0;
        }
        catch (Exception exception)
        {
            if (CloudErrors.IsUnauthorized(exception))
                await session.HandleUnauthorizedAsync(exception);

            Devices = [];
            HasDevices = false;
            DevicesStatus = CloudErrors.Describe(exception);
        }
        finally
        {
            IsLoadingDevices = false;
        }
    }

    public async Task<bool> RevokeDeviceAsync(Guid deviceId)
    {
        if (IsBusy)
            return false;

        IsBusy = true;
        try
        {
            await admin.RevokeDeviceAsync(deviceId);
            await LoadDevicesAsync();
            return true;
        }
        catch (Exception exception)
        {
            if (CloudErrors.IsUnauthorized(exception))
                await session.HandleUnauthorizedAsync(exception);

            DevicesStatus = CloudErrors.Describe(exception);
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<bool> DeleteCloudDataAsync()
    {
        if (IsBusy || IsDeletingCloudData)
            return false;

        IsBusy = true;
        IsDeletingCloudData = true;
        try
        {
            await admin.DeleteFamilyAsync(FamilyAdminService.DeleteConfirmation);
            await ClearLocalLinkedArtifactsAsync();
            Refresh();
            return true;
        }
        catch (Exception exception)
        {
            if (CloudErrors.IsUnauthorized(exception))
                await session.HandleUnauthorizedAsync(exception);

            return false;
        }
        finally
        {
            IsDeletingCloudData = false;
            IsBusy = false;
        }
    }

    public async Task<bool> UnlinkAsync()
    {
        var outcome = await UnlinkWithOutcomeAsync();
        return outcome is not null;
    }

    public async Task<UnlinkOutcome?> UnlinkWithOutcomeAsync()
    {
        if (IsBusy)
            return null;

        IsBusy = true;
        try
        {
            var outcome = await pairing.UnlinkWithStatusAsync();
            await ClearLocalLinkedArtifactsAsync();
            Refresh();
            Unlinked?.Invoke(this, EventArgs.Empty);
            return outcome;
        }
        catch (Exception)
        {
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<bool> RetryPendingRevokeAsync()
    {
        if (IsBusy)
            return false;

        IsBusy = true;
        try
        {
            var completed = await pairing.RetryPendingRevokeAsync();
            Refresh();
            return completed;
        }
        catch (Exception)
        {
            Refresh();
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ClearLocalLinkedArtifactsAsync()
    {
        liveSnapshotViewModel?.ResetAllState();
        if (snapshotKeyStore is not null)
        {
            try
            {
                await snapshotKeyStore.ClearAsync();
            }
            catch
            {
            }
        }

        pushDedupe?.Clear();
        subscriptionStore?.Clear();
        coordinator.OnUnlinked();
        cache.Clear();
    }
}
