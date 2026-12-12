using Android.Views;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.Core.Presentation;

namespace EduFocus.Parent.App.Views;

[QueryProperty(nameof(DeviceIdParam), "deviceId")]
[QueryProperty(nameof(DesktopNameParam), "name")]
public partial class LiveSnapshotModalPage : ContentPage
{
    private readonly LiveSnapshotViewModel _viewModel;
    private Microsoft.Maui.Controls.Window? _attachedWindow;
    private double _startScale = 1.0;

    public LiveSnapshotModalPage()
    {
        InitializeComponent();
        _viewModel = ServiceHelper.GetService<LiveSnapshotViewModel>();
        BindingContext = _viewModel;
    }

    public string? DeviceIdParam
    {
        set
        {
            if (Guid.TryParse(value, out var parsed) && parsed != Guid.Empty)
            {
                _viewModel.ConfigureTarget(parsed, _viewModel.DesktopDisplayName);
            }
        }
    }

    public string? DesktopNameParam
    {
        set
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                _viewModel.ConfigureTarget(_viewModel.TargetDesktopDeviceId, Uri.UnescapeDataString(value));
            }
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();

        SetFlagSecure(enabled: true);
        AttachWindowLifecycleHooks();

        _viewModel.SnapshotDecoded += OnSnapshotDecoded;
        _viewModel.ImagesPurged += OnImagesPurged;
        _viewModel.OpenPaywallRequested += OnOpenPaywallRequested;

        _ = _viewModel.InitializeAsync();
    }

    protected override void OnDisappearing()
    {
        _viewModel.SnapshotDecoded -= OnSnapshotDecoded;
        _viewModel.ImagesPurged -= OnImagesPurged;
        _viewModel.OpenPaywallRequested -= OnOpenPaywallRequested;

        DetachWindowLifecycleHooks();

        // Purge RAM buffers and clear ImageSource handles BEFORE releasing FLAG_SECURE.
        ClearImageControls();
        _viewModel.PurgeNow(showPurgedNotice: false);
        SetFlagSecure(enabled: false);

        base.OnDisappearing();
    }

    private void AttachWindowLifecycleHooks()
    {
        DetachWindowLifecycleHooks();
        var windows = Microsoft.Maui.Controls.Application.Current?.Windows;
        var window = Window ?? (windows is { Count: > 0 } ? windows[0] : null);
        if (window is null)
            return;

        _attachedWindow = window;
        _attachedWindow.Deactivated += OnWindowBackgrounded;
        _attachedWindow.Stopped += OnWindowBackgrounded;
    }

    private void DetachWindowLifecycleHooks()
    {
        if (_attachedWindow is null)
            return;

        _attachedWindow.Deactivated -= OnWindowBackgrounded;
        _attachedWindow.Stopped -= OnWindowBackgrounded;
        _attachedWindow = null;
    }

    private void OnWindowBackgrounded(object? sender, EventArgs e)
    {
        // Immediately wipe decrypted JPEG bytes if the parent switches apps or locks the screen.
        MainThread.BeginInvokeOnMainThread(() =>
        {
            ClearImageControls();
            _viewModel.PurgeNow(showPurgedNotice: true);
        });
    }

    private void OnSnapshotDecoded()
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            ResetImageZoom(ScreenSnapshotImage);
            ResetImageZoom(WebcamSnapshotImage);

            var screenBytes = _viewModel.GetScreenJpegCopyOrNull();
            ScreenSnapshotImage.Source = screenBytes is { Length: > 0 }
                ? ImageSource.FromStream(() => new MemoryStream(screenBytes, writable: false))
                : null;

            var webcamBytes = _viewModel.GetWebcamJpegCopyOrNull();
            WebcamSnapshotImage.Source = webcamBytes is { Length: > 0 }
                ? ImageSource.FromStream(() => new MemoryStream(webcamBytes, writable: false))
                : null;
        });
    }

    private void OnImagesPurged() =>
        MainThread.BeginInvokeOnMainThread(ClearImageControls);

    private void ClearImageControls()
    {
        ScreenSnapshotImage.Source = null;
        WebcamSnapshotImage.Source = null;
        ResetImageZoom(ScreenSnapshotImage);
        ResetImageZoom(WebcamSnapshotImage);
    }

    private void OnOpenPaywallRequested()
    {
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            ClearImageControls();
            _viewModel.PurgeNow(showPurgedNotice: false);
            if (Shell.Current is not null)
                await Shell.Current.GoToAsync("paywall");
        });
    }

    private async void OnCloseClicked(object? sender, EventArgs e)
    {
        ClearImageControls();
        _viewModel.PurgeNow(showPurgedNotice: false);
        if (Shell.Current is not null)
            await Shell.Current.GoToAsync("..");
    }

    private void OnImagePinchUpdated(object? sender, PinchGestureUpdatedEventArgs e)
    {
        if (sender is not Image image)
            return;

        switch (e.Status)
        {
            case GestureStatus.Started:
                _startScale = image.Scale;
                image.AnchorX = e.ScaleOrigin.X;
                image.AnchorY = e.ScaleOrigin.Y;
                break;

            case GestureStatus.Running:
                var nextScale = Math.Clamp(_startScale * e.Scale, 1.0, 4.0);
                image.Scale = nextScale;
                break;

            case GestureStatus.Completed:
            case GestureStatus.Canceled:
                if (image.Scale < 1.05)
                    ResetImageZoom(image);
                break;
        }
    }

    private void OnImageDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Image image)
            ResetImageZoom(image);
    }

    private static void ResetImageZoom(Image image)
    {
        image.Scale = 1.0;
        image.AnchorX = 0.5;
        image.AnchorY = 0.5;
    }

    private static void SetFlagSecure(bool enabled)
    {
        try
        {
            var activity = Platform.CurrentActivity;
            var androidWindow = activity?.Window;
            if (androidWindow is null)
                return;

            if (enabled)
                androidWindow.AddFlags(WindowManagerFlags.Secure);
            else
                androidWindow.ClearFlags(WindowManagerFlags.Secure);
        }
        catch
        {
        }
    }
}
