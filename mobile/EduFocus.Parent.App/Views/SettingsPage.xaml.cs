using System.Diagnostics;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.App.ViewModels;
using EduFocus.Parent.Core.Pairing;
using EduFocus.Parent.Core.Presentation;

namespace EduFocus.Parent.App.Views;

public partial class SettingsPage : ContentPage
{
    private readonly SettingsViewModel _viewModel;
    private bool _navigating;
    private bool _acting;

    public SettingsPage()
    {
        InitializeComponent();
        _viewModel = ServiceHelper.GetService<SettingsViewModel>();
        BindingContext = _viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.Refresh();
        _ = RefreshPushAsync();
        _ = _viewModel.LoadUnreadNotificationsAsync();
        _ = _viewModel.LoadDevicesAsync();
        _ = _viewModel.LoadSubscriptionAsync();
    }

    private async Task RefreshPushAsync()
    {
        await ServiceHelper.GetService<PushCoordinator>().SyncEndpointAsync();
        _viewModel.Refresh();
    }

    private async void OnPairClicked(object sender, EventArgs e)
    {
        if (_navigating)
            return;

        _navigating = true;
        try
        {
            await Shell.Current.GoToAsync("//pairing");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Pairing navigation failed: {ex.GetType().Name}");
        }
        finally
        {
            _navigating = false;
        }
    }

    private async void OnEnableNotificationsClicked(object sender, EventArgs e)
    {
        if (_acting)
            return;

        _acting = true;
        try
        {
            await _viewModel.EnableNotificationsAsync(this);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Notification permission failed: {ex.GetType().Name}");
        }
        finally
        {
            _acting = false;
        }
    }

    private async void OnPrivacyTapped(object sender, TappedEventArgs e)
    {
        if (_navigating)
            return;

        _navigating = true;
        try
        {
            await Shell.Current.GoToAsync("privacy");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Privacy navigation failed: {ex.GetType().Name}");
        }
        finally
        {
            _navigating = false;
        }
    }

    private async void OnNotificationCenterTapped(object sender, TappedEventArgs e)
    {
        if (_navigating)
            return;

        _navigating = true;
        try
        {
            await Shell.Current.GoToAsync("notifications");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Notification center navigation failed: {ex.GetType().Name}");
        }
        finally
        {
            _navigating = false;
        }
    }

    private async void OnNotificationPreferencesTapped(object sender, TappedEventArgs e)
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

    private async void OnOpenSubscriptionPaywallClicked(object sender, EventArgs e)
    {
        if (_navigating)
            return;

        _navigating = true;
        try
        {
            await Shell.Current.GoToAsync("paywall");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Subscription paywall navigation failed: {ex.GetType().Name}");
        }
        finally
        {
            _navigating = false;
        }
    }

    private async void OnRevokeDeviceClicked(object sender, EventArgs e)
    {
        if (_acting || sender is not Button { BindingContext: SettingsDeviceItem device })
            return;

        _acting = true;
        try
        {
            var confirmed = await DisplayAlertAsync(
                "Thu hồi thiết bị?",
                $"{device.Name} sẽ ngừng nhận thông báo và không xem được dữ liệu cho đến khi ghép nối lại.",
                "Thu hồi",
                "Hủy");
            if (!confirmed)
                return;

            if (!await _viewModel.RevokeDeviceAsync(device.Id))
            {
                if (!_viewModel.IsLinked)
                    return;

                await DisplayAlertAsync(
                    "Không thu hồi được",
                    "Vui lòng kiểm tra kết nối mạng và thử lại.",
                    "OK");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Device revoke failed: {ex.GetType().Name}");
        }
        finally
        {
            _acting = false;
        }
    }

    private async void OnDeleteCloudDataClicked(object sender, EventArgs e)
    {
        if (_acting)
            return;

        _acting = true;
        try
        {
            var confirmation = await DisplayPromptAsync(
                "Xóa dữ liệu trên cloud?",
                "Toàn bộ dữ liệu học tập và liên kết của gia đình trên cloud sẽ bị xóa vĩnh viễn. Nhập XÓA để xác nhận.",
                "Xóa vĩnh viễn",
                "Hủy",
                placeholder: "XÓA",
                maxLength: 8);
            if (confirmation is null)
                return;

            if (confirmation.Trim() != FamilyAdminService.DeleteConfirmation)
            {
                await DisplayAlertAsync(
                    "Chưa xóa dữ liệu",
                    "Bạn phải nhập đúng chữ XÓA để xác nhận.",
                    "OK");
                return;
            }

            if (await _viewModel.DeleteCloudDataAsync())
            {
                await DisplayAlertAsync(
                    "Đã xóa dữ liệu cloud",
                    "Ứng dụng đã ngắt kết nối. Bạn có thể ghép nối lại bằng mã mới trên máy tính.",
                    "OK");
                await Shell.Current.GoToAsync("//welcome");
            }
            else if (_viewModel.IsLinked)
            {
                await DisplayAlertAsync(
                    "Không xóa được dữ liệu",
                    "Kiểm tra kết nối mạng và thử lại.",
                    "OK");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Cloud data delete failed: {ex.GetType().Name}");
        }
        finally
        {
            _acting = false;
        }
    }

    private async void OnUnlinkClicked(object sender, EventArgs e)
    {
        if (_acting)
            return;

        _acting = true;
        try
        {
            var confirmed = await DisplayAlertAsync(
                "Ngắt kết nối?",
                "Điện thoại sẽ ngừng nhận thông báo và xóa mã truy cập. Dữ liệu học tập trên máy tính không bị ảnh hưởng.",
                "Ngắt kết nối",
                "Hủy");
            if (!confirmed)
                return;

            var outcome = await _viewModel.UnlinkWithOutcomeAsync();
            if (outcome == UnlinkOutcome.Revoked)
            {
                await DisplayAlertAsync(
                    "Đã ngắt kết nối",
                    "Mã truy cập đã được thu hồi trên máy chủ. Bạn có thể ghép nối lại bất cứ lúc nào bằng mã mới trên máy tính.",
                    "OK");
                await Shell.Current.GoToAsync("//welcome");
            }
            else if (outcome == UnlinkOutcome.PendingRevoke)
            {
                await DisplayAlertAsync(
                    "Đã ngắt trên điện thoại — chờ thu hồi trên cloud",
                    "Điện thoại đã dừng nhận thông báo và xóa dữ liệu đệm, nhưng chưa xác nhận thu hồi được mã truy cập trên máy chủ. Ứng dụng sẽ tự thử lại khi có mạng (hoặc bạn có thể thu hồi thiết bị trong EduFocus trên máy tính).",
                    "OK");
            }
            else if (outcome == UnlinkOutcome.LocalOnlyUnconfirmed)
            {
                await DisplayAlertAsync(
                    "Đã xóa liên kết trên điện thoại",
                    "Điện thoại đã xóa mã truy cập và dữ liệu cục bộ, nhưng chưa thể xác nhận thu hồi trên máy chủ. Để thu hồi hoàn toàn, hãy xóa thiết bị này trong mục Cloud của EduFocus trên máy tính.",
                    "OK");
                await Shell.Current.GoToAsync("//welcome");
            }
            else
            {
                await DisplayAlertAsync(
                    "Không thể ngắt kết nối",
                    "Vui lòng thử lại sau.",
                    "OK");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Unlink failed: {ex.GetType().Name}");
        }
        finally
        {
            _acting = false;
        }
    }

    private async void OnRetryPendingRevokeClicked(object sender, EventArgs e)
    {
        if (_acting)
            return;

        _acting = true;
        try
        {
            if (await _viewModel.RetryPendingRevokeAsync())
            {
                await DisplayAlertAsync(
                    "Đã thu hồi liên kết",
                    "Mã truy cập cũ trên máy chủ đã được thu hồi hoàn tất.",
                    "OK");
            }
            else
            {
                await DisplayAlertAsync(
                    "Chưa thể thu hồi trên máy chủ",
                    "Vui lòng kiểm tra kết nối mạng và thử lại.",
                    "OK");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Pending revoke retry failed: {ex.GetType().Name}");
        }
        finally
        {
            _acting = false;
        }
    }
}
