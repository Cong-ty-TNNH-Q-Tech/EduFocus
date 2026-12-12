using System.Security.Cryptography;
using Android.Views;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.Core.Presentation;

namespace EduFocus.Parent.App.Views;

[QueryProperty(nameof(DeviceIdParam), "deviceId")]
[QueryProperty(nameof(DesktopNameParam), "name")]
public partial class LiveSnapshotModalPage : ContentPage
{
    private static readonly object SecureGate = new();
    private static int _secureScopeCount;
    private static bool _windowHadPreExistingSecureFlag;

    private readonly LiveSnapshotViewModel _viewModel;
    private Microsoft.Maui.Controls.Window? _attachedWindow;
    private byte[]? _renderedScreenBytes;
    private byte[]? _renderedWebcamBytes;
    private bool _holdsSecureScope;
    private bool _isAppearingActive;
    private int _closingOrNavigating;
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

        _isAppearingActive = true;
        Interlocked.Exchange(ref _closingOrNavigating, 0);
        AcquireFlagSecure();
        AttachWindowLifecycleHooks();
        _viewModel.OnViewerAttached();

        _viewModel.SnapshotDecoded -= OnSnapshotDecoded;
        _viewModel.ImagesPurged -= OnImagesPurged;
        _viewModel.OpenPaywallRequested -= OnOpenPaywallRequested;

        _viewModel.SnapshotDecoded += OnSnapshotDecoded;
        _viewModel.ImagesPurged += OnImagesPurged;
        _viewModel.OpenPaywallRequested += OnOpenPaywallRequested;

        _ = _viewModel.InitializeAsync();
    }

    protected override void OnDisappearing()
    {
        TeardownSecureViewer();
        base.OnDisappearing();
    }

    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        if (args.NewHandler is null)
        {
            TeardownSecureViewer();
        }

        base.OnHandlerChanging(args);
    }

    private void TeardownSecureViewer()
    {
        _isAppearingActive = false;
        _viewModel.SnapshotDecoded -= OnSnapshotDecoded;
        _viewModel.ImagesPurged -= OnImagesPurged;
        _viewModel.OpenPaywallRequested -= OnOpenPaywallRequested;

        DetachWindowLifecycleHooks();

        // Purge RAM buffers, cancel any in-flight capture, and clear ImageSource handles BEFORE releasing FLAG_SECURE.
        ClearImageControls();
        _viewModel.OnViewerDetached();
        ReleaseFlagSecure();
    }

    private void AttachWindowLifecycleHooks()
    {
        DetachWindowLifecycleHooks();
        var windows = Microsoft.Maui.Controls.Application.Current?.Windows;
        var window = Window ?? (windows is { Count: > 0 } ? windows[0] : null);
        if (window is null)
            return;

        _attachedWindow = window;
        _attachedWindow.Activated += OnWindowForegrounded;
        _attachedWindow.Resumed += OnWindowForegrounded;
        _attachedWindow.Deactivated += OnWindowBackgrounded;
        _attachedWindow.Stopped += OnWindowBackgrounded;
    }

    private void DetachWindowLifecycleHooks()
    {
        if (_attachedWindow is null)
            return;

        _attachedWindow.Activated -= OnWindowForegrounded;
        _attachedWindow.Resumed -= OnWindowForegrounded;
        _attachedWindow.Deactivated -= OnWindowBackgrounded;
        _attachedWindow.Stopped -= OnWindowBackgrounded;
        _attachedWindow = null;
    }

    private void OnWindowForegrounded(object? sender, EventArgs e)
    {
        MainThread.BeginInvokeOnMainThread(() => _viewModel.OnWindowForegrounded());
    }

    private void OnWindowBackgrounded(object? sender, EventArgs e)
    {
        // Immediately wipe decrypted JPEG bytes and cancel post-auth in-flight requests if the parent switches apps or locks the screen.
        MainThread.BeginInvokeOnMainThread(() =>
        {
            ClearImageControls();
            _viewModel.OnWindowBackgrounded();
        });
    }

    private void OnSnapshotDecoded()
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            ClearImageControls();
            if (!_isAppearingActive)
            {
                _viewModel.PurgeNow(showPurgedNotice: false);
                return;
            }

            var screenBytes = _viewModel.GetScreenJpegCopyOrNull();
            _renderedScreenBytes = screenBytes;
            ScreenSnapshotImage.Source = screenBytes is { Length: > 0 }
                ? ImageSource.FromStream(() =>
                    ReferenceEquals(_renderedScreenBytes, screenBytes)
                        ? new MemoryStream(screenBytes, writable: false)
                        : Stream.Null)
                : null;

            var webcamBytes = _viewModel.GetWebcamJpegCopyOrNull();
            _renderedWebcamBytes = webcamBytes;
            WebcamSnapshotImage.Source = webcamBytes is { Length: > 0 }
                ? ImageSource.FromStream(() =>
                    ReferenceEquals(_renderedWebcamBytes, webcamBytes)
                        ? new MemoryStream(webcamBytes, writable: false)
                        : Stream.Null)
                : null;
        });
    }

    private void OnImagesPurged() =>
        MainThread.BeginInvokeOnMainThread(ClearImageControls);

    private void ClearImageControls()
    {
        ScreenSnapshotImage.Source = null;
        WebcamSnapshotImage.Source = null;

        if (_renderedScreenBytes is { } screenBuf)
        {
            _renderedScreenBytes = null;
            CryptographicOperations.ZeroMemory(screenBuf);
        }

        if (_renderedWebcamBytes is { } webcamBuf)
        {
            _renderedWebcamBytes = null;
            CryptographicOperations.ZeroMemory(webcamBuf);
        }

        ResetImageZoom(ScreenSnapshotImage);
        ResetImageZoom(WebcamSnapshotImage);
    }

    private void OnOpenPaywallRequested()
    {
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (Interlocked.CompareExchange(ref _closingOrNavigating, 1, 0) != 0)
                return;

            try
            {
                ClearImageControls();
                _viewModel.OnViewerDetached();
                if (Shell.Current is not null)
                    await Shell.Current.GoToAsync("paywall");
            }
            finally
            {
                Interlocked.Exchange(ref _closingOrNavigating, 0);
            }
        });
    }

    private async void OnCloseClicked(object? sender, EventArgs e)
    {
        if (Interlocked.CompareExchange(ref _closingOrNavigating, 1, 0) != 0)
            return;

        try
        {
            ClearImageControls();
            _viewModel.OnViewerDetached();
            if (Shell.Current is not null)
                await Shell.Current.GoToAsync("..");
        }
        finally
        {
            Interlocked.Exchange(ref _closingOrNavigating, 0);
        }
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

    private void AcquireFlagSecure()
    {
        if (_holdsSecureScope)
            return;

        _holdsSecureScope = true;
        try
        {
            var androidWindow = Platform.CurrentActivity?.Window;
            if (androidWindow is null)
                return;

            lock (SecureGate)
            {
                if (_secureScopeCount == 0)
                {
                    var currentFlags = androidWindow.Attributes?.Flags ?? 0;
                    _windowHadPreExistingSecureFlag = (currentFlags & WindowManagerFlags.Secure) != 0;
                    androidWindow.AddFlags(WindowManagerFlags.Secure);
                }

                _secureScopeCount++;
            }
        }
        catch
        {
        }
    }

    private void ReleaseFlagSecure()
    {
        if (!_holdsSecureScope)
            return;

        _holdsSecureScope = false;
        try
        {
            var androidWindow = Platform.CurrentActivity?.Window;
            lock (SecureGate)
            {
                if (_secureScopeCount > 0)
                    _secureScopeCount--;

                if (_secureScopeCount == 0)
                {
                    if (!_windowHadPreExistingSecureFlag)
                        androidWindow?.ClearFlags(WindowManagerFlags.Secure);
                    _windowHadPreExistingSecureFlag = false;
                }
            }
        }
        catch
        {
        }
    }
}
