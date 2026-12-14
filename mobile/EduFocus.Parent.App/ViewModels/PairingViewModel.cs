using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Parent.Core;
using EduFocus.Parent.Core.Pairing;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Settings;

namespace EduFocus.Parent.App.ViewModels;

/// <summary>
/// Pairing screen logic: QR scan or 8-character code, server URL for self-host,
/// replacement confirmation when already linked, and 429 countdown. The token
/// returned by the claim is stored by <see cref="IPairingService"/> and never
/// touches this view model. Untrusted QR/deep-link URLs are never persisted onto
/// <see cref="CloudBaseUrl"/> until a claim succeeds (#167).
/// </summary>
public sealed partial class PairingViewModel : ObservableObject
{
    private const string CameraDeniedMessage =
        "Ứng dụng chưa có quyền dùng camera. Bạn có thể nhập mã thủ công hoặc cấp quyền trong Cài đặt.";

    private readonly IPairingService _pairing;
    private readonly AppState _appState;
    private readonly ParentSettingsStore _settings;

    private IDispatcherTimer? _retryTimer;
    private DateTimeOffset _retryUntilUtc;
    private Guid? _prefillSessionId;
    private string? _prefillCode;
    private string? _prefillCloudBaseUrl;
    private bool _preserveStatusOnNextAppear;

    [ObservableProperty] private string _cloudBaseUrl;
    [ObservableProperty] private bool _isServerOptionsExpanded;
    [ObservableProperty] private string _codeInput = string.Empty;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isScannerActive;
    [ObservableProperty] private bool _isAlreadyLinked;
    [ObservableProperty] private bool _cameraPermissionDenied;
    [ObservableProperty] private bool _isRateLimited;
    [ObservableProperty] private string _retryText = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _statusIsError;

    public PairingViewModel(IPairingService pairing, AppState appState, ParentSettingsStore settings)
    {
        _pairing = pairing ?? throw new ArgumentNullException(nameof(pairing));
        _appState = appState ?? throw new ArgumentNullException(nameof(appState));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _cloudBaseUrl = DefaultCloudBaseUrl;
    }

    public event EventHandler? PairingSucceeded;

    public bool LastClaimPreservedFamily { get; private set; }

    public Func<Task<bool>>? ConfirmReplaceAsync { get; set; }

    public bool IsNotBusy => !IsBusy;

    public bool CanSubmit => !IsBusy && !IsRateLimited && CodeInput.Trim().Length > 0;

    public bool HasStatusMessage => StatusMessage.Length > 0;

    public bool IsInsecureUrl => EffectiveTargetUrl.TrimStart()
        .StartsWith("http://", StringComparison.OrdinalIgnoreCase);

    public bool HasDefaultCloudUrl => !string.IsNullOrWhiteSpace(DefaultCloudBaseUrl);

    public bool ShowServerUrlEditor => !HasDefaultCloudUrl || IsServerOptionsExpanded;

    public bool ShowServerOptionsToggle => HasDefaultCloudUrl;

    public string ServerOptionsToggleText => IsServerOptionsExpanded
        ? "Ẩn tùy chọn máy chủ Cloud Relay"
        : $"Máy chủ Cloud Relay: {EffectiveTargetUrl} (Thay đổi)";

    public bool ShowStartScanner => !IsScannerActive;

    public bool ShowStopScanner => IsScannerActive;

    public string LinkedBannerText =>
        $"Điện thoại đang ghép nối với {(_appState.DesktopName ?? _settings.DesktopName ?? "một máy tính")}. "
        + "Quét mã từ máy tính học sinh mới trên cùng máy chủ sẽ thêm máy tính vào gia đình hiện tại; nếu khác gia đình/máy chủ, liên kết cũ sẽ được thay thế.";

    private string DefaultCloudBaseUrl =>
        _settings.CloudBaseUrl ?? _appState.CloudBaseUrl ?? BuildConfig.CloudRelayBaseUrl;

    private string EffectiveTargetUrl => _prefillCloudBaseUrl ?? CloudBaseUrl;

    partial void OnIsBusyChanged(bool value) => NotifyComputed();

    partial void OnIsRateLimitedChanged(bool value) => NotifyComputed();

    partial void OnIsScannerActiveChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowStartScanner));
        OnPropertyChanged(nameof(ShowStopScanner));
    }

    partial void OnCodeInputChanged(string value)
    {
        if (_prefillCode is not null
            && (!PairingCodeInput.TryNormalize(value, out var normalized)
                || !string.Equals(normalized, _prefillCode, StringComparison.Ordinal)))
        {
            ClearPrefillBinding();
        }

        OnPropertyChanged(nameof(CanSubmit));
    }

    partial void OnCloudBaseUrlChanged(string value)
    {
        // Manual edit to the server URL overrides any deep-link target URL.
        if (_prefillCloudBaseUrl is not null
            && !string.Equals(value?.Trim(), DefaultCloudBaseUrl, StringComparison.OrdinalIgnoreCase))
        {
            _prefillCloudBaseUrl = null;
        }

        NotifyServerUrlState();
    }

    partial void OnIsServerOptionsExpandedChanged(bool value) => NotifyServerUrlState();

    partial void OnStatusMessageChanged(string value) => OnPropertyChanged(nameof(HasStatusMessage));

    public void RefreshLinkedState()
    {
        IsAlreadyLinked = _appState.IsLinked;
        if (!IsBusy && _prefillCode is null)
        {
            CloudBaseUrl = DefaultCloudBaseUrl;
            CodeInput = string.Empty;
            if (!_preserveStatusOnNextAppear)
            {
                SetStatus(string.Empty, false);
            }
        }

        _preserveStatusOnNextAppear = false;
        CameraPermissionDenied = false;
        OnPropertyChanged(nameof(LinkedBannerText));
        NotifyServerUrlState();
    }

    public void ResetTransientState()
    {
        if (IsBusy)
            return;

        ClearPrefillBinding();
        _preserveStatusOnNextAppear = false;
        IsServerOptionsExpanded = false;
        CodeInput = string.Empty;
        CloudBaseUrl = DefaultCloudBaseUrl;
        CameraPermissionDenied = false;
        if (!IsRateLimited)
        {
            SetStatus(string.Empty, false);
        }
    }

    public void SetScannerActive(bool active)
    {
        if (active)
            CameraPermissionDenied = false;

        IsScannerActive = active;
    }

    public void ReportCameraPermissionDenied()
    {
        CameraPermissionDenied = true;
        IsScannerActive = false;
        SetStatus(CameraDeniedMessage, true);
    }

    public async Task HandleScannedPayloadAsync(string? raw)
    {
        if (IsBusy || IsRateLimited)
            return;

        if (!PairingPayloadParser.TryParse(raw, AllowInsecure, out var payload, out var error))
        {
            SetStatus(error ?? "Mã QR không hợp lệ.", true);
            return;
        }

        ClearPrefillBinding();
        CodeInput = payload!.Code;
        IsScannerActive = false;
        await ClaimAsync(payload.Code, payload.CloudBaseUrl, payload.SessionId);
    }

    public void PrefillFromLink(string? raw)
    {
        _preserveStatusOnNextAppear = true;

        if (!PairingPayloadParser.TryParse(raw, AllowInsecure, out var payload, out var error))
        {
            ClearPrefillBinding();
            CodeInput = string.Empty;
            SetStatus(error ?? "Liên kết ghép nối không hợp lệ.", true);
            return;
        }

        IsScannerActive = false;
        _prefillSessionId = payload!.SessionId;
        _prefillCode = payload.Code;
        _prefillCloudBaseUrl = payload.CloudBaseUrl;
        CodeInput = payload.Code;
        NotifyServerUrlState();
        SetStatus(
            $"Đã nhận liên kết ghép nối ({payload.CloudBaseUrl}). Kiểm tra mã rồi bấm “Ghép nối” để hoàn tất.",
            false);
    }

    [RelayCommand]
    private void ToggleServerOptions() => IsServerOptionsExpanded = !IsServerOptionsExpanded;

    [RelayCommand]
    private async Task SubmitAsync()
    {
        if (IsBusy)
            return;

        if (IsRateLimited)
        {
            SetStatus("Bạn đã thử quá nhiều lần. Vui lòng đợi hết thời gian đếm ngược.", true);
            return;
        }

        if (!PairingCodeInput.TryNormalize(CodeInput, out var code))
        {
            SetStatus(PairingCodeInput.Hint, true);
            return;
        }

        var isPrefilledSubmission = _prefillCode is not null
            && string.Equals(code, _prefillCode, StringComparison.Ordinal);
        var candidateUrl = isPrefilledSubmission && !string.IsNullOrWhiteSpace(_prefillCloudBaseUrl)
            ? _prefillCloudBaseUrl
            : CloudBaseUrl;

        if (!CloudServerUrl.TryNormalize(candidateUrl, AllowInsecure, out var url, out var urlError))
        {
            IsServerOptionsExpanded = true;
            SetStatus(urlError ?? "Địa chỉ cloud không hợp lệ.", true);
            return;
        }

        var sessionId = isPrefilledSubmission ? _prefillSessionId : null;
        await ClaimAsync(code, url!.GetLeftPart(UriPartial.Path).TrimEnd('/'), sessionId);
    }

    private async Task ClaimAsync(string code, string cloudBaseUrl, Guid? sessionId)
    {
        var replacing = _appState.IsLinked;
        var previousFamilyId = _appState.FamilyId ?? _settings.FamilyId;
        if (replacing && ConfirmReplaceAsync is { } confirm && !await confirm())
            return;

        IsBusy = true;
        LastClaimPreservedFamily = false;
        SetStatus(replacing ? "Đang ghép nối thiết bị..." : "Đang ghép nối...", false);

        try
        {
            var response = await _pairing.ClaimAsync(
                new PairingClaim(code, cloudBaseUrl, sessionId),
                Identity(),
                replaceExisting: replacing);

            LastClaimPreservedFamily = replacing
                && previousFamilyId is { } existingFamilyId
                && existingFamilyId == response.FamilyId;

            IsScannerActive = false;
            CameraPermissionDenied = false;
            ClearPrefillBinding();
            _preserveStatusOnNextAppear = false;
            IsServerOptionsExpanded = false;
            CodeInput = string.Empty;
            CloudBaseUrl = DefaultCloudBaseUrl;
            RefreshLinkedState();
            SetStatus($"Ghép nối thành công với {response.DesktopName}.", false);
            PairingSucceeded?.Invoke(this, EventArgs.Empty);
        }
        catch (PairingException ex)
        {
            if (ex.Failure == PairingFailure.RateLimited && ex.RetryAfter is { } retryAfter)
                StartRetryCountdown(retryAfter);

            SetStatus(ex.Message, true);
        }
        catch (Exception)
        {
            SetStatus("Không thể ghép nối lúc này. Vui lòng thử lại.", true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ClearPrefillBinding()
    {
        _prefillSessionId = null;
        _prefillCode = null;
        _prefillCloudBaseUrl = null;
        NotifyServerUrlState();
    }

    private void NotifyServerUrlState()
    {
        OnPropertyChanged(nameof(IsInsecureUrl));
        OnPropertyChanged(nameof(HasDefaultCloudUrl));
        OnPropertyChanged(nameof(ShowServerUrlEditor));
        OnPropertyChanged(nameof(ShowServerOptionsToggle));
        OnPropertyChanged(nameof(ServerOptionsToggleText));
    }

    private void StartRetryCountdown(TimeSpan retryAfter)
    {
        _retryUntilUtc = DateTimeOffset.UtcNow
            + (retryAfter > TimeSpan.Zero ? retryAfter : TimeSpan.FromSeconds(30));
        IsRateLimited = true;

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            IsRateLimited = false;
            return;
        }

        if (_retryTimer is null)
        {
            _retryTimer = dispatcher.CreateTimer();
            _retryTimer.Interval = TimeSpan.FromSeconds(1);
            _retryTimer.Tick += OnRetryTick;
        }

        if (!_retryTimer.IsRunning)
            _retryTimer.Start();

        UpdateRetryText();
    }

    private void OnRetryTick(object? sender, EventArgs e) => UpdateRetryText();

    private void UpdateRetryText()
    {
        var remaining = _retryUntilUtc - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            _retryTimer?.Stop();
            IsRateLimited = false;
            RetryText = string.Empty;
            return;
        }

        RetryText = FormattableString.Invariant(
            $"Có thể thử lại sau {(int)remaining.TotalMinutes:00}:{remaining.Seconds:00}.");
    }

    private void NotifyComputed()
    {
        OnPropertyChanged(nameof(IsNotBusy));
        OnPropertyChanged(nameof(CanSubmit));
    }

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        StatusIsError = isError;
    }

    private static bool AllowInsecure =>
#if DEBUG
        true;
#else
        false;
#endif

    private static MobileDeviceIdentity Identity()
    {
        var name = DeviceInfo.Current.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 128)
            name = "Điện thoại phụ huynh";

        var platform = DeviceInfo.Current.Platform == DevicePlatform.Android ? "android" : "ios";
        return new MobileDeviceIdentity(
            name,
            platform,
            AppInfo.Current.VersionString,
            FamilyCalendar.TryNormalizeIanaForClaim(TimeZoneInfo.Local.Id));
    }
}
