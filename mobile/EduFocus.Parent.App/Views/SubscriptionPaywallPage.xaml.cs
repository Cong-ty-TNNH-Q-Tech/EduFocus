using System.ComponentModel;
using System.Diagnostics;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.Core.Pairing;
using EduFocus.Parent.Core.Presentation;
using ZXing.Net.Maui;
using ZXing.Net.Maui.Controls;

namespace EduFocus.Parent.App.Views;

public partial class SubscriptionPaywallPage : ContentPage
{
    private readonly SubscriptionPaywallViewModel _viewModel;
    private Microsoft.Maui.Controls.Window? _attachedWindow;
    private bool _subscribed;
    private bool _acting;

    public SubscriptionPaywallPage()
    {
        InitializeComponent();
        _viewModel = ServiceHelper.GetService<SubscriptionPaywallViewModel>();
        BindingContext = _viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        SubscribeEvents();
        AttachWindowLifecycleHooks();
        _viewModel.SetViewForegroundState(true);
        UpdateQrCodeView();
        await _viewModel.LoadAsync();
        UpdateQrCodeView();
    }

    protected override void OnDisappearing()
    {
        _viewModel.SetViewForegroundState(false);
        DetachWindowLifecycleHooks();
        UnsubscribeEvents();
        base.OnDisappearing();
    }

    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        if (args.NewHandler is null)
        {
            _viewModel.SetViewForegroundState(false);
            DetachWindowLifecycleHooks();
            UnsubscribeEvents();
        }

        base.OnHandlerChanging(args);
    }

    private void AttachWindowLifecycleHooks()
    {
        DetachWindowLifecycleHooks();
        var windows = Microsoft.Maui.Controls.Application.Current?.Windows;
        var window = Window ?? (windows is { Count: > 0 } ? windows[0] : null);
        if (window is null)
            return;

        _attachedWindow = window;
        _attachedWindow.Resumed += OnWindowResumed;
        _attachedWindow.Activated += OnWindowResumed;
    }

    private void DetachWindowLifecycleHooks()
    {
        if (_attachedWindow is null)
            return;

        _attachedWindow.Resumed -= OnWindowResumed;
        _attachedWindow.Activated -= OnWindowResumed;
        _attachedWindow = null;
    }

    private void OnWindowResumed(object? sender, EventArgs e) =>
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                await _viewModel.OnAppResumedAsync();
                UpdateQrCodeView();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Paywall resume refresh failed: {ex.GetType().Name}");
            }
        });

    protected override bool OnBackButtonPressed()
    {
        // When the subscription has expired, block dismissing the paywall via
        // hardware back so the parent either activates a plan/voucher or uses
        // the explicit Unlink / Delete (INV-PRIV-01) escape hatch.
        if (_viewModel.IsPaywallLocked && !_viewModel.IsUnlocked)
            return true;

        return base.OnBackButtonPressed();
    }

    private void SubscribeEvents()
    {
        if (_subscribed)
            return;

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.Unlocked += OnSubscriptionUnlocked;
        _subscribed = true;
    }

    private void UnsubscribeEvents()
    {
        if (!_subscribed)
            return;

        _subscribed = false;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.Unlocked -= OnSubscriptionUnlocked;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SubscriptionPaywallViewModel.QrPayload))
        {
            MainThread.BeginInvokeOnMainThread(UpdateQrCodeView);
        }
    }

    private void OnSubscriptionUnlocked(object? sender, EventArgs e) =>
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                if (Navigation.NavigationStack.Count > 1)
                    await Shell.Current.GoToAsync("..");
                else
                    await Shell.Current.GoToAsync("//overview");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Paywall unlock navigation failed: {ex.GetType().Name}");
            }
        });

    private void UpdateQrCodeView()
    {
        if (string.IsNullOrWhiteSpace(_viewModel.QrPayload))
        {
            VietQrHost.Content = null;
            return;
        }

        if (VietQrHost.Content is BarcodeGeneratorView existing)
        {
            existing.Value = _viewModel.QrPayload;
            return;
        }

        VietQrHost.Content = new BarcodeGeneratorView
        {
            Format = BarcodeFormat.QrCode,
            Value = _viewModel.QrPayload,
            ForegroundColor = Colors.Black,
            BackgroundColor = Colors.White,
            BarcodeMargin = 1,
            HorizontalOptions = LayoutOptions.Fill,
            VerticalOptions = LayoutOptions.Fill,
        };
    }

    private void OnPlanOptionTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Border { BindingContext: PaywallPlanOption option })
            _viewModel.SelectPlan(option);
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        if (_acting || (_viewModel.IsPaywallLocked && !_viewModel.IsUnlocked))
            return;

        _acting = true;
        try
        {
            if (Navigation.NavigationStack.Count > 1)
                await Shell.Current.GoToAsync("..");
            else
                await Shell.Current.GoToAsync("//overview");
        }
        finally
        {
            _acting = false;
        }
    }

    private async void OnCopyTransferContentClicked(object sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_viewModel.CheckoutTransferContentText))
            return;

        try
        {
            await Clipboard.Default.SetTextAsync(_viewModel.CheckoutTransferContentText);
            await DisplayAlertAsync("Đã sao chép", "Đã sao chép nội dung chuyển khoản vào bộ nhớ tạm.", "OK");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Copy transfer content failed: {ex.GetType().Name}");
        }
    }

    private async void OnOpenCheckoutUrlClicked(object sender, EventArgs e)
    {
        var url = _viewModel.ActiveCheckout?.CheckoutUrl;
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return;

        try
        {
            await Launcher.Default.OpenAsync(uri);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Open checkout URL failed: {ex.GetType().Name}");
        }
    }

    private async void OnOpenPrivacyClicked(object sender, EventArgs e)
    {
        if (_acting)
            return;

        _acting = true;
        try
        {
            await Shell.Current.GoToAsync("privacy");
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
                "Ngắt kết nối thiết bị?",
                "Điện thoại sẽ xóa mã truy cập và dừng nhận thông báo mà không cần thanh toán. Dữ liệu học tập trên máy tính không bị ảnh hưởng.",
                "Ngắt kết nối",
                "Hủy");
            if (!confirmed)
                return;

            var outcome = await _viewModel.UnlinkWithoutPayingAsync();
            if (outcome is not null)
            {
                await ClearUnlinkedArtifactsAsync();
                await Shell.Current.GoToAsync("//welcome");
            }
        }
        finally
        {
            _acting = false;
        }
    }

    private async void OnDeleteFamilyDataClicked(object sender, EventArgs e)
    {
        if (_acting)
            return;

        _acting = true;
        try
        {
            var confirmation = await DisplayPromptAsync(
                "Xóa vĩnh viễn dữ liệu cloud?",
                "Toàn bộ dữ liệu học tập và liên kết của gia đình trên cloud sẽ bị xóa ngay lập tức mà không cần thanh toán. Nhập XÓA để xác nhận.",
                "Xóa vĩnh viễn",
                "Hủy",
                placeholder: "XÓA",
                maxLength: 8);
            if (confirmation is null)
                return;

            if (await _viewModel.DeleteFamilyCloudDataWithoutPayingAsync(confirmation))
            {
                await ClearUnlinkedArtifactsAsync();
                await DisplayAlertAsync(
                    "Đã xóa dữ liệu gia đình",
                    "Toàn bộ dữ liệu trên cloud đã được xóa vĩnh viễn.",
                    "OK");
                await Shell.Current.GoToAsync("//welcome");
            }
        }
        finally
        {
            _acting = false;
        }
    }

    private static async Task ClearUnlinkedArtifactsAsync()
    {
        ServiceHelper.GetService<EduFocus.Parent.Core.Presentation.LiveSnapshotViewModel>().ResetAllState();
        ServiceHelper.GetService<EduFocus.Parent.Core.Presentation.NotificationBadgeService>().Reset();
        try
        {
            await ServiceHelper.GetService<EduFocus.Parent.Core.Snapshots.ISnapshotKeyStore>().ClearAsync();
        }
        catch
        {
        }

        PushNotificationPresenter.ClearAlertNotifications();
        ServiceHelper.GetService<EduFocus.Parent.Core.Push.PushNotificationDedupe>().Clear();
        ServiceHelper.GetService<EduFocus.Parent.Core.Presentation.ParentDataCache>().Clear();
        ServiceHelper.GetService<PushCoordinator>().OnUnlinked();
    }
}
