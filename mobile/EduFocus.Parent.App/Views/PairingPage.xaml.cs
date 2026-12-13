using System.ComponentModel;
using System.Diagnostics;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.App.ViewModels;
using EduFocus.Parent.Core.Billing;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Push;
using EduFocus.Parent.Core.Snapshots;
using ZXing.Net.Maui;
using ZXing.Net.Maui.Controls;

namespace EduFocus.Parent.App.Views;

public partial class PairingPage : ContentPage, IQueryAttributable
{
    private readonly PairingViewModel _viewModel;
    private bool _propertyChangedSubscribed;
    private bool _handlingScan;
    private bool _togglingScanner;
    private bool _navigating;
    private bool _completingPairing;

    public PairingPage()
    {
        InitializeComponent();
        _viewModel = ServiceHelper.GetService<PairingViewModel>();
        BindingContext = _viewModel;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("data", out var value) && value is string data)
            _viewModel.PrefillFromLink(data);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        SubscribeViewModel();
        _viewModel.RefreshLinkedState();
        _viewModel.ConfirmReplaceAsync = ConfirmReplaceAsync;
        _viewModel.PairingSucceeded -= OnPairingSucceeded;
        _viewModel.PairingSucceeded += OnPairingSucceeded;
        UpdateScanner();
    }

    protected override void OnDisappearing()
    {
        _viewModel.PairingSucceeded -= OnPairingSucceeded;
        _viewModel.ConfirmReplaceAsync = null;
        _viewModel.SetScannerActive(false);
        if (!_completingPairing)
        {
            _viewModel.ResetTransientState();
        }

        UnsubscribeViewModel();
        TeardownScanner();
        base.OnDisappearing();
    }

    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        if (args.NewHandler is null)
        {
            _viewModel.PairingSucceeded -= OnPairingSucceeded;
            _viewModel.ConfirmReplaceAsync = null;
            UnsubscribeViewModel();
            TeardownScanner();
        }

        base.OnHandlerChanging(args);
    }

    private void SubscribeViewModel()
    {
        if (_propertyChangedSubscribed)
            return;

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _propertyChangedSubscribed = true;
    }

    private void UnsubscribeViewModel()
    {
        if (!_propertyChangedSubscribed)
            return;

        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _propertyChangedSubscribed = false;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PairingViewModel.IsScannerActive))
            UpdateScanner();
    }

    private void UpdateScanner()
    {
        if (_viewModel.IsScannerActive)
        {
            if (ScannerHost.Content is not null)
                return;

            var scanner = new CameraBarcodeReaderView
            {
                IsDetecting = true,
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Fill,
            };
            SemanticProperties.SetDescription(scanner, "Khung quét mã QR ghép nối từ máy tính");
            scanner.BarcodesDetected += OnBarcodesDetected;
            ScannerHost.Content = scanner;
        }
        else
        {
            TeardownScanner();
        }
    }

    private void TeardownScanner()
    {
        if (ScannerHost.Content is not CameraBarcodeReaderView scanner)
        {
            ScannerHost.Content = null;
            return;
        }

        try
        {
            scanner.BarcodesDetected -= OnBarcodesDetected;
            scanner.IsDetecting = false;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"QR scanner stop failed: {ex.GetType().Name}");
        }

        ScannerHost.Content = null;

        try
        {
            scanner.Handler?.DisconnectHandler();
            (scanner as IDisposable)?.Dispose();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"QR scanner dispose failed: {ex.GetType().Name}");
        }
    }

    private async void OnBarcodesDetected(object? sender, BarcodeDetectionEventArgs e)
    {
        if (_handlingScan)
            return;

        var raw = e.Results?.FirstOrDefault()?.Value;
        if (string.IsNullOrWhiteSpace(raw))
            return;

        try
        {
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                if (_handlingScan)
                    return;

                _handlingScan = true;
                try
                {
                    _viewModel.SetScannerActive(false);
                    TeardownScanner();
                    await _viewModel.HandleScannedPayloadAsync(raw);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"QR scan handling failed: {ex.GetType().Name}");
                }
                finally
                {
                    _handlingScan = false;
                }
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"QR scan dispatch failed: {ex.GetType().Name}");
        }
    }

    private async void OnToggleScannerClicked(object sender, EventArgs e)
    {
        if (_togglingScanner)
            return;

        _togglingScanner = true;
        try
        {
            if (_viewModel.IsScannerActive)
            {
                _viewModel.SetScannerActive(false);
                return;
            }

            var status = await Permissions.RequestAsync<Permissions.Camera>();
            if (status == PermissionStatus.Granted)
                _viewModel.SetScannerActive(true);
            else
                _viewModel.ReportCameraPermissionDenied();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Camera toggle failed: {ex.GetType().Name}");
            _viewModel.SetScannerActive(false);
        }
        finally
        {
            _togglingScanner = false;
        }
    }

    private void OnOpenPermissionSettingsClicked(object sender, EventArgs e) =>
        AppInfo.Current.ShowSettingsUI();

    protected override bool OnBackButtonPressed()
    {
        Dispatcher.Dispatch(async () => await NavigateBackAsync());
        return true;
    }

    private async void OnBackClicked(object sender, EventArgs e) =>
        await NavigateBackAsync();

    private async Task NavigateBackAsync()
    {
        if (_navigating || _completingPairing)
            return;

        _navigating = true;
        try
        {
            _viewModel.SetScannerActive(false);
            TeardownScanner();

            if (!_viewModel.IsAlreadyLinked)
            {
                await Shell.Current.GoToAsync("//welcome");
                return;
            }

            var settings = ServiceHelper.GetService<EduFocus.Parent.Core.Settings.ParentSettingsStore>();
            if (!settings.QuietHoursOnboardingDone)
            {
                await Shell.Current.GoToAsync("quiet-hours-onboarding");
                return;
            }

            var subscriptionStore = ServiceHelper.GetService<SubscriptionStateStore>();
            if (subscriptionStore.CurrentStatus is null)
            {
                try
                {
                    await subscriptionStore.RefreshAsync();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Pairing back subscription check failed: {ex.GetType().Name}");
                }
            }

            if (subscriptionStore.IsPaywallRequired)
            {
                PushTapRouter.ConsumePending();
                await Shell.Current.GoToAsync("//overview", animate: false);
                await Shell.Current.GoToAsync("paywall", animate: false);
                return;
            }

            await Shell.Current.GoToAsync("//settings");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Pairing back navigation failed: {ex.GetType().Name}");
        }
        finally
        {
            _navigating = false;
        }
    }

    private async Task<bool> ConfirmReplaceAsync() =>
        await DisplayAlertAsync(
            "Thêm máy tính hoặc đổi liên kết?",
            "Nếu mã ghép nối thuộc máy tính học sinh mới trên cùng máy chủ, máy tính đó sẽ được thêm vào gia đình hiện tại và giữ nguyên gói bản quyền. Nếu thuộc gia đình hoặc máy chủ khác, liên kết cũ sẽ được thay thế.",
            "Tiếp tục",
            "Hủy");

    private async void OnPairingSucceeded(object? sender, EventArgs e)
    {
        if (_completingPairing)
            return;

        _completingPairing = true;
        try
        {
            var preservedFamily = _viewModel.LastClaimPreservedFamily;
            WssPushService.Stop();
            ServiceHelper.GetService<SessionExpiryService>().Reset();
            ServiceHelper.GetService<LiveSnapshotViewModel>().ResetAllState();

            var subscriptionStore = ServiceHelper.GetService<SubscriptionStateStore>();
            if (!preservedFamily)
            {
                ServiceHelper.GetService<PushNotificationDedupe>().Clear();
                PushNotificationPresenter.ClearAlertNotifications();
                ServiceHelper.GetService<NotificationBadgeService>().Reset();
                subscriptionStore.Clear();
            }

            _ = ServiceHelper.GetService<ILiveSnapshotService>().EnsureDeviceSnapshotKeyRegisteredAsync();

            try
            {
                await subscriptionStore.RefreshAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Post-pairing subscription check failed: {ex.GetType().Name}");
            }

            await DisplayAlertAsync(
                "Ghép nối thành công",
                "Từ giờ bạn sẽ nhận thông báo và báo cáo tổng hợp từ máy tính.",
                "Tiếp tục");

            try
            {
                var coordinator = ServiceHelper.GetService<PushCoordinator>();
                await coordinator.EnableNotificationsAsync(this, forceReconnect: true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Push setup skipped: {ex.GetType().Name}");
            }

            var settings = ServiceHelper.GetService<EduFocus.Parent.Core.Settings.ParentSettingsStore>();
            if (!settings.QuietHoursOnboardingDone)
            {
                await Shell.Current.GoToAsync("quiet-hours-onboarding");
            }
            else
            {
                await Shell.Current.GoToAsync("//overview", animate: false);
                if (subscriptionStore.IsPaywallRequired)
                {
                    PushTapRouter.ConsumePending();
                    await Shell.Current.GoToAsync("paywall", animate: false);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Pairing completion flow failed: {ex.GetType().Name}");
        }
        finally
        {
            _completingPairing = false;
        }
    }
}
