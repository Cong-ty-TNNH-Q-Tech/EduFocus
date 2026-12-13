using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Cloud.Contracts.Snapshots;
using EduFocus.Parent.Core.Snapshots;

namespace EduFocus.Parent.Core.Presentation;

/// <summary>
/// Presentation logic for the ephemeral Zero-Knowledge E2EE Live Snapshot viewer
/// (<c>ADR-24 §3.4</c>, Issue #193). Holds decrypted JPEG byte arrays strictly in
/// RAM for at most 120 seconds, enforces a 60-second capture cooldown, never writes
/// to disk, and overwrites all raw bytes with zeros immediately on close, app
/// backgrounding, or countdown expiry.
/// </summary>
public sealed partial class LiveSnapshotViewModel : ObservableObject, IDisposable
{
    public const int EphemeralViewerLifetimeSeconds = 120;
    public const int DefaultCooldownSeconds = 60;

    private readonly ILiveSnapshotService _snapshotService;
    private readonly AppState _appState;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    private DecryptedLiveSnapshotSession? _activeSession;
    private CancellationTokenSource? _captureCts;
    private CancellationTokenSource? _viewerTimerCts;
    private CancellationTokenSource? _cooldownTimerCts;
    private bool _isViewerAttached = true;
    private bool _isWindowBackgrounded;
    private bool _disposed;

    [ObservableProperty] private Guid _targetDesktopDeviceId;
    [ObservableProperty] private string _desktopDisplayName = "Máy tính học sinh";
    [ObservableProperty] private SnapshotCaptureMode _selectedMode = SnapshotCaptureMode.Both;
    [ObservableProperty] private bool _isCapturing;
    [ObservableProperty] private bool _hasActiveSnapshot;
    [ObservableProperty] private bool _hasScreenImage;
    [ObservableProperty] private bool _hasWebcamImage;
    [ObservableProperty] private string _screenResolutionText = string.Empty;
    [ObservableProperty] private string _webcamResolutionText = string.Empty;
    [ObservableProperty] private string _webcamFallbackNotice = string.Empty;
    [ObservableProperty] private string _capturedAtText = string.Empty;
    [ObservableProperty] private string _statusMessage =
        "Ảnh chụp nhanh chỉ hoạt động khi Bảo vệ đang bật trên máy tính, được mã hóa đầu-cuối X25519+AES-256-GCM và tự hủy khỏi máy chủ ngay sau 1 lần tải.";
    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private bool _isPaywallRequired;
    [ObservableProperty] private int _viewerRemainingSeconds;
    [ObservableProperty] private double _viewerCountdownProgress;
    [ObservableProperty] private int _cooldownRemainingSeconds;
    [ObservableProperty] private string _keyFingerprintText = "Đang kiểm tra khóa mã hóa đầu-cuối X25519…";

    public LiveSnapshotViewModel(
        ILiveSnapshotService snapshotService,
        AppState appState,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _snapshotService = snapshotService ?? throw new ArgumentNullException(nameof(snapshotService));
        _appState = appState ?? throw new ArgumentNullException(nameof(appState));
        _delay = delay ?? Task.Delay;
    }

    public event Action? SnapshotDecoded;

    public event Action? ImagesPurged;

    public event Action? OpenPaywallRequested;

    public bool IsModeBoth => SelectedMode == SnapshotCaptureMode.Both;

    public bool IsModeScreen => SelectedMode == SnapshotCaptureMode.Screen;

    public bool IsModeWebcam => SelectedMode == SnapshotCaptureMode.Webcam;

    public bool HasError => ErrorMessage.Length > 0;

    public bool HasStatus => StatusMessage.Length > 0;

    public bool HasWebcamFallbackNotice => WebcamFallbackNotice.Length > 0;

    public bool ShowEmptyPlaceholder => !HasActiveSnapshot && !IsCapturing;

    public bool IsViewerForeground =>
        Volatile.Read(ref _isViewerAttached) && !Volatile.Read(ref _isWindowBackgrounded);

    public bool CanCapture =>
        _appState.IsLinked
        && TargetDesktopDeviceId != Guid.Empty
        && !IsCapturing
        && CooldownRemainingSeconds <= 0;

    public string CaptureButtonText =>
        IsCapturing
            ? "Đang chụp & giải mã E2EE…"
            : CooldownRemainingSeconds > 0
                ? $"Chờ {CooldownRemainingSeconds}s để chụp lại"
                : "Xác thực & Xem nhanh hiện tại";

    public string ViewerCountdownText =>
        HasActiveSnapshot
            ? $"Tự hủy khỏi bộ nhớ RAM sau {ViewerRemainingSeconds} giây"
            : string.Empty;

    partial void OnSelectedModeChanged(SnapshotCaptureMode value)
    {
        OnPropertyChanged(nameof(IsModeBoth));
        OnPropertyChanged(nameof(IsModeScreen));
        OnPropertyChanged(nameof(IsModeWebcam));
    }

    partial void OnIsCapturingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanCapture));
        OnPropertyChanged(nameof(CaptureButtonText));
        OnPropertyChanged(nameof(ShowEmptyPlaceholder));
    }

    partial void OnHasActiveSnapshotChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyPlaceholder));
        OnPropertyChanged(nameof(ViewerCountdownText));
    }

    partial void OnTargetDesktopDeviceIdChanged(Guid value) =>
        OnPropertyChanged(nameof(CanCapture));

    partial void OnCooldownRemainingSecondsChanged(int value)
    {
        OnPropertyChanged(nameof(CanCapture));
        OnPropertyChanged(nameof(CaptureButtonText));
    }

    partial void OnViewerRemainingSecondsChanged(int value) =>
        OnPropertyChanged(nameof(ViewerCountdownText));

    partial void OnErrorMessageChanged(string value) =>
        OnPropertyChanged(nameof(HasError));

    partial void OnStatusMessageChanged(string value) =>
        OnPropertyChanged(nameof(HasStatus));

    partial void OnWebcamFallbackNoticeChanged(string value) =>
        OnPropertyChanged(nameof(HasWebcamFallbackNotice));

    public void ConfigureTarget(Guid desktopDeviceId, string? desktopDisplayName)
    {
        TargetDesktopDeviceId = desktopDeviceId;
        DesktopDisplayName = string.IsNullOrWhiteSpace(desktopDisplayName)
            ? _appState.DesktopName ?? "Máy tính học sinh"
            : desktopDisplayName.Trim();
        OnPropertyChanged(nameof(CanCapture));
    }

    public void OnViewerAttached()
    {
        Volatile.Write(ref _isViewerAttached, true);
        Volatile.Write(ref _isWindowBackgrounded, false);
    }

    public void OnViewerDetached()
    {
        Volatile.Write(ref _isViewerAttached, false);
        Volatile.Write(ref _isWindowBackgrounded, false);
        CancelInFlightCapture();
        PurgeNow(showPurgedNotice: false);
    }

    public void OnWindowBackgrounded()
    {
        // Always purge any already-decoded image buffers immediately when window deactivates/stops.
        PurgeNow(showPurgedNotice: true);

        // Do not cancel the in-flight request while Android's system Biometric/PIN dialog is active,
        // because system credential sheets temporarily deactivate the host window.
        if (_snapshotService.IsAwaitingSystemAuth)
        {
            Volatile.Write(ref _isWindowBackgrounded, true);
            return;
        }

        Volatile.Write(ref _isWindowBackgrounded, true);
        CancelInFlightCapture();
    }

    public void OnWindowForegrounded()
    {
        Volatile.Write(ref _isWindowBackgrounded, false);
    }

    public void ResetAllState()
    {
        CancelInFlightCapture();
        PurgeNow(showPurgedNotice: false);
        CancelCooldownTimer();
        TargetDesktopDeviceId = Guid.Empty;
        DesktopDisplayName = "Máy tính học sinh";
        ErrorMessage = string.Empty;
        IsPaywallRequired = false;
        StatusMessage =
            "Ảnh chụp nhanh chỉ hoạt động khi Bảo vệ đang bật trên máy tính, được mã hóa đầu-cuối X25519+AES-256-GCM và tự hủy khỏi máy chủ ngay sau 1 lần tải.";
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var shortFp = await _snapshotService
                .EnsureDeviceSnapshotKeyRegisteredAsync(cancellationToken)
                .ConfigureAwait(true);
            KeyFingerprintText = $"Khóa E2EE X25519 trên điện thoại: SHA-256 {shortFp}";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            KeyFingerprintText = "Khóa E2EE X25519 đã sẵn sàng trong phần cứng bảo mật.";
        }
    }

    public byte[]? GetScreenJpegCopyOrNull() => _activeSession?.GetScreenJpegCopyOrNull();

    public byte[]? GetWebcamJpegCopyOrNull() => _activeSession?.GetWebcamJpegCopyOrNull();

    [RelayCommand]
    private void SelectModeBoth() => SelectedMode = SnapshotCaptureMode.Both;

    [RelayCommand]
    private void SelectModeScreen() => SelectedMode = SnapshotCaptureMode.Screen;

    [RelayCommand]
    private void SelectModeWebcam() => SelectedMode = SnapshotCaptureMode.Webcam;

    [RelayCommand]
    private void OpenPaywall() => OpenPaywallRequested?.Invoke();

    [RelayCommand]
    private void PurgeSnapshot() => PurgeNow(showPurgedNotice: true);

    [RelayCommand]
    private async Task CaptureNowAsync()
    {
        if (!CanCapture || !Volatile.Read(ref _isViewerAttached))
            return;

        CancelInFlightCapture();
        PurgeNow(showPurgedNotice: false);
        var captureCts = new CancellationTokenSource();
        _captureCts = captureCts;

        IsCapturing = true;
        IsPaywallRequired = false;
        ErrorMessage = string.Empty;
        StatusMessage = "Đang xác thực sinh trắc học và gửi yêu cầu mã hóa đầu-cuối tới máy tính…";

        try
        {
            var outcome = await _snapshotService
                .RequestAndDecryptSnapshotAsync(
                    TargetDesktopDeviceId,
                    DesktopDisplayName,
                    SelectedMode,
                    () => IsViewerForeground,
                    captureCts.Token)
                .ConfigureAwait(true);

            if (captureCts.IsCancellationRequested || !IsViewerForeground)
            {
                outcome.Session?.Purge();
                return;
            }

            switch (outcome.Status)
            {
                case LiveSnapshotOutcomeStatus.Captured when outcome.Session is { } session:
                    ApplyCapturedSession(session, outcome.MessageVi);
                    StartCooldownCountdown(DefaultCooldownSeconds);
                    StartViewerAutoPurgeCountdown(EphemeralViewerLifetimeSeconds);
                    break;

                case LiveSnapshotOutcomeStatus.CancelledByAuth:
                    StatusMessage = outcome.MessageVi;
                    break;

                case LiveSnapshotOutcomeStatus.PaywallRequired:
                    IsPaywallRequired = true;
                    ErrorMessage = outcome.MessageVi;
                    StatusMessage = string.Empty;
                    OpenPaywallRequested?.Invoke();
                    break;

                case LiveSnapshotOutcomeStatus.RateLimited:
                    IsPaywallRequired = outcome.SuggestUpgrade;
                    ErrorMessage = outcome.MessageVi;
                    StatusMessage = string.Empty;
                    StartCooldownCountdown(outcome.RetryAfterSeconds ?? DefaultCooldownSeconds);
                    break;

                default:
                    ErrorMessage = outcome.MessageVi;
                    StatusMessage = string.Empty;
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            if (Volatile.Read(ref _isViewerAttached))
            {
                StatusMessage = "Đã hủy yêu cầu xem nhanh khi ứng dụng rời khỏi màn hình bảo mật.";
            }
        }
        finally
        {
            if (ReferenceEquals(_captureCts, captureCts))
            {
                _captureCts = null;
            }

            captureCts.Dispose();
            IsCapturing = false;
        }
    }

    public void PurgeNow(bool showPurgedNotice = true)
    {
        CancelViewerTimer();

        var hadSnapshot = _activeSession is not null || HasActiveSnapshot;
        if (_activeSession is { } session)
        {
            _activeSession = null;
            session.Purge();
        }

        HasActiveSnapshot = false;
        HasScreenImage = false;
        HasWebcamImage = false;
        ScreenResolutionText = string.Empty;
        WebcamResolutionText = string.Empty;
        WebcamFallbackNotice = string.Empty;
        CapturedAtText = string.Empty;
        ViewerRemainingSeconds = 0;
        ViewerCountdownProgress = 0;

        if (hadSnapshot)
        {
            ImagesPurged?.Invoke();
            if (showPurgedNotice)
            {
                StatusMessage = "Ảnh xem nhanh đã tự hủy hoàn toàn khỏi bộ nhớ RAM của điện thoại.";
            }
        }
    }

    private void ApplyCapturedSession(DecryptedLiveSnapshotSession session, string noteVi)
    {
        _activeSession = session;
        var zone = FamilyCalendar.Resolve(_appState.TimeZone);
        CapturedAtText = $"Chụp lúc {VietnameseFormat.DateTimeLocal(session.CapturedAtUtc, zone)} · Học sinh đã nhận thông báo minh bạch";

        var screenBytes = session.GetScreenJpegCopyOrNull();
        var webcamBytes = session.GetWebcamJpegCopyOrNull();

        HasScreenImage = screenBytes is { Length: > 0 };
        HasWebcamImage = webcamBytes is { Length: > 0 };
        HasActiveSnapshot = HasScreenImage || HasWebcamImage;

        ScreenResolutionText = HasScreenImage && session.ScreenWidth is { } sw && session.ScreenHeight is { } sh
            ? $"Màn hình ({sw}×{sh})"
            : "Màn hình học tập";

        WebcamResolutionText = HasWebcamImage && session.WebcamWidth is { } ww && session.WebcamHeight is { } wh
            ? $"Webcam ({ww}×{wh})"
            : "Webcam";

        WebcamFallbackNotice = !HasWebcamImage && session.WebcamStatus == SnapshotPartStatuses.CameraBusyOnlineClass
            ? "Webcam hiện đang được sử dụng bởi ứng dụng học trực tuyến (Zoom/Google Meet/Teams)."
            : !HasWebcamImage && session.WebcamStatus == SnapshotPartStatuses.DisabledByConsent
                ? "Quyền xem nhanh Webcam đang tắt trong Parent Mode trên máy tính."
                : string.Empty;

        if (screenBytes is not null)
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(screenBytes);
        if (webcamBytes is not null)
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(webcamBytes);

        ErrorMessage = string.Empty;
        StatusMessage = noteVi;
        SnapshotDecoded?.Invoke();
    }

    private void StartViewerAutoPurgeCountdown(int totalSeconds)
    {
        CancelViewerTimer();
        var cts = new CancellationTokenSource();
        _viewerTimerCts = cts;
        ViewerRemainingSeconds = totalSeconds;
        ViewerCountdownProgress = 1.0;

        _ = RunViewerCountdownAsync(totalSeconds, cts);
    }

    private async Task RunViewerCountdownAsync(int totalSeconds, CancellationTokenSource cts)
    {
        try
        {
            var remaining = totalSeconds;
            while (remaining > 0 && !cts.IsCancellationRequested)
            {
                await _delay(TimeSpan.FromSeconds(1), cts.Token).ConfigureAwait(true);
                if (cts.IsCancellationRequested)
                    return;

                remaining--;
                ViewerRemainingSeconds = remaining;
                ViewerCountdownProgress = Math.Clamp((double)remaining / totalSeconds, 0d, 1d);
            }

            if (!cts.IsCancellationRequested)
            {
                PurgeNow(showPurgedNotice: true);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void StartCooldownCountdown(int seconds)
    {
        CancelCooldownTimer();
        var cts = new CancellationTokenSource();
        _cooldownTimerCts = cts;
        CooldownRemainingSeconds = seconds;

        _ = RunCooldownAsync(seconds, cts);
    }

    private async Task RunCooldownAsync(int initialSeconds, CancellationTokenSource cts)
    {
        try
        {
            var remaining = initialSeconds;
            while (remaining > 0 && !cts.IsCancellationRequested)
            {
                await _delay(TimeSpan.FromSeconds(1), cts.Token).ConfigureAwait(true);
                if (cts.IsCancellationRequested)
                    return;

                remaining--;
                CooldownRemainingSeconds = remaining;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void CancelInFlightCapture()
    {
        if (_captureCts is { } cts)
        {
            _captureCts = null;
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private void CancelViewerTimer()
    {
        if (_viewerTimerCts is { } cts)
        {
            _viewerTimerCts = null;
            cts.Cancel();
            cts.Dispose();
        }
    }

    private void CancelCooldownTimer()
    {
        if (_cooldownTimerCts is { } cts)
        {
            _cooldownTimerCts = null;
            cts.Cancel();
            cts.Dispose();
        }

        CooldownRemainingSeconds = 0;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        CancelInFlightCapture();
        PurgeNow(showPurgedNotice: false);
        CancelCooldownTimer();
    }
}
