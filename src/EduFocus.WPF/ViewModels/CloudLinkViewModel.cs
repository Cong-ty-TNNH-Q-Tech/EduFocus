using System.Globalization;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.Security;
using EduFocus.UseCases.Cloud;
using EduFocus.WPF.Services;

namespace EduFocus.WPF.ViewModels;

/// <summary>
/// "Kết nối điện thoại" card inside Parent Mode (UC15, UC18, issue #89). Only
/// talks to <see cref="ICloudLinkUseCase"/>; the desktop token never reaches
/// this view model, the QR payload and pairing code are never logged, and
/// pairing is polled every 5 seconds only while the card is actually open.
/// </summary>
public sealed partial class CloudLinkViewModel : ObservableObject
{
    public const string DeleteConfirmationWord = "XÓA";

    public static readonly TimeSpan PairingPollInterval = TimeSpan.FromSeconds(5);

    private const string SessionExpiredMessage =
        "Phiên Parent Mode đã hết hạn. Vui lòng đăng nhập lại.";

    private static readonly string DesktopKind = "Mobile";

    private readonly ICloudLinkUseCase _links;
    private readonly ICloudOutboxNotifier _notifier;
    private readonly IClipboardService _clipboard;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly ICloudOutboxUseCase? _outbox;
    private readonly ILicenseEntitlementUseCase? _licenseEntitlements;

    private DateTimeOffset? _lastPollAtUtc;
    private DateTime? _pairingExpiresAtUtc;
    private Guid? _qrSessionId;
    private long _operationGeneration;
    private bool _windowOpen;
    private bool _sectionVisible;
    private bool _refreshing;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _consentAccepted;
    [ObservableProperty] private string _cloudBaseUrl = CloudRelayDefaults.GetBaseUrl();
    [ObservableProperty] private bool _isServerOptionsExpanded;
    [ObservableProperty] private string _desktopName = CloudRelayDefaults.GetDesktopName();
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _statusIsError;

    [ObservableProperty] private bool _isCloudEnabled;
    [ObservableProperty] private bool _isLinked;
    [ObservableProperty] private bool _hasActivePairing;
    [ObservableProperty] private bool _isPairingExpired;
    [ObservableProperty] private string _pairingCode = string.Empty;
    [ObservableProperty] private string _pairingCountdown = string.Empty;
    [ObservableProperty] private ImageSource? _qrImage;

    [ObservableProperty] private string _linkedDeviceText = "Chưa có điện thoại nào được ghép nối.";
    [ObservableProperty] private string _linkedSinceText = "Chưa ghép nối.";
    [ObservableProperty] private string _lastSyncText = "Chưa đồng bộ lần nào.";
    [ObservableProperty] private string _pendingEventsText = "Không có sự kiện chờ gửi.";
    [ObservableProperty] private string _lastErrorText = string.Empty;

    [ObservableProperty] private bool _activitySharingConsent;
    [ObservableProperty] private bool _screenSnapshotConsent;
    [ObservableProperty] private bool _webcamSnapshotConsent;
    [ObservableProperty] private IReadOnlyList<TrustedSnapshotDeviceDto> _trustedSnapshotDevices = [];

    [ObservableProperty] private bool _showUnlinkConfirm;
    [ObservableProperty] private bool _deleteCloudData;
    [ObservableProperty] private string _deleteConfirmation = string.Empty;

    [ObservableProperty] private string _licensePlanText = "Bảo vệ cục bộ Miễn phí (Chưa ghép nối Cloud)";
    [ObservableProperty] private string _licenseBadgeText = "Miễn phí cục bộ";
    [ObservableProperty] private string _licenseSchoolNameText = string.Empty;
    [ObservableProperty] private string _licenseExpiryText = "Bảo vệ Web/Chatbot AI & Lịch học cục bộ không giới hạn thời gian.";
    [ObservableProperty] private string _licenseEntitlementsText = "Chặn Web/Chatbot AI, Lịch học tự động, Chế độ Phụ huynh PIN & Giám sát tư thế cơ bản.";
    [ObservableProperty] private string _licenseWarningText = string.Empty;

    public CloudLinkViewModel(
        ICloudLinkUseCase links,
        ICloudOutboxNotifier notifier,
        IClipboardService clipboard,
        IAppLogger logger,
        TimeProvider timeProvider,
        ICloudOutboxUseCase? outbox = null,
        ILicenseEntitlementUseCase? licenseEntitlements = null)
    {
        _links = links ?? throw new ArgumentNullException(nameof(links));
        _notifier = notifier ?? throw new ArgumentNullException(nameof(notifier));
        _clipboard = clipboard ?? throw new ArgumentNullException(nameof(clipboard));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _outbox = outbox;
        _licenseEntitlements = licenseEntitlements;
    }

    public event EventHandler? PrivacyNoticeRequested;

    public bool IsNotBusy => !IsBusy;

    public bool CanEnable => ConsentAccepted && !IsBusy;

    public bool CanCreateNewPairing =>
        IsCloudEnabled && !HasActivePairing && !IsBusy;

    public bool ShowEnablePanel => !IsCloudEnabled;

    public bool ShowPairingPanel => IsCloudEnabled && (!IsLinked || HasPairingMaterial);

    public bool ShowLinkedPanel => IsLinked;

    public bool HasPairingMaterial => !string.IsNullOrEmpty(PairingCode) || QrImage is not null;

    public bool ShowPairingMaterial => HasPairingMaterial;

    public bool ShowPairingPrompt => IsCloudEnabled && !IsLinked && !HasPairingMaterial;

    public bool HasStatusMessage => StatusMessage.Length > 0;

    public bool HasLastError => LastErrorText.Length > 0;

    public bool CanToggleActivitySharing => IsLinked && ConsentAccepted && !IsBusy;

    public bool CanToggleSnapshotConsent => IsLinked && ConsentAccepted && !IsBusy;

    public bool HasTrustedSnapshotDevices => TrustedSnapshotDevices.Count > 0;

    public bool HasSnapshotKeyConflict => TrustedSnapshotDevices.Any(d => d.HasRemoteKeyConflict);

    public string ScreenSnapshotButtonText => ScreenSnapshotConsent
        ? "Tắt xem nhanh Màn hình"
        : "Bật xem nhanh Màn hình";

    public string WebcamSnapshotButtonText => WebcamSnapshotConsent
        ? "Tắt xem nhanh Webcam"
        : "Bật xem nhanh Webcam";

    public string SnapshotConsentStatusText => (ScreenSnapshotConsent, WebcamSnapshotConsent) switch
    {
        (true, true) =>
            "Đang cấp quyền xem nhanh Màn hình & Webcam (chỉ khi đang bật Bảo vệ · mã hóa đầu-cuối tự hủy · luôn báo minh bạch cho học sinh).",
        (true, false) =>
            "Đang cấp quyền xem nhanh Màn hình · Webcam đang tắt (chỉ khi đang bật Bảo vệ · mã hóa đầu-cuối tự hủy).",
        (false, true) =>
            "Đang cấp quyền xem nhanh Webcam · Màn hình đang tắt (chỉ khi đang bật Bảo vệ · mã hóa đầu-cuối tự hủy).",
        _ =>
            "Đang tắt xem nhanh màn hình và webcam từ xa.",
    };

    public bool CanRefreshLicense => IsLinked && !IsBusy && _licenseEntitlements is not null;

    public bool HasLicenseSchoolName => LicenseSchoolNameText.Length > 0;

    public bool HasLicenseWarning => LicenseWarningText.Length > 0;

    public string ActivitySharingStatusText => ActivitySharingConsent
        ? "Đang chia sẻ tên ứng dụng và trang web trong các phiên học được bảo vệ."
        : "Đang tắt chia sẻ tên ứng dụng và trang web. Phụ huynh chỉ nhận thông báo tổng hợp.";

    public string ActivitySharingButtonText => ActivitySharingConsent
        ? "Tắt chia sẻ hoạt động chi tiết"
        : "Bật chia sẻ hoạt động chi tiết";

    public bool IsInsecureUrl =>
        CloudBaseUrl.TrimStart().StartsWith("http://", StringComparison.OrdinalIgnoreCase);

    public bool HasConfiguredDefaultUrl =>
        !string.IsNullOrWhiteSpace(CloudRelayDefaults.GetBaseUrl());

    public bool ShowCloudServerEditor =>
        !HasConfiguredDefaultUrl || IsServerOptionsExpanded || string.IsNullOrWhiteSpace(CloudBaseUrl);

    public bool ShowCloudServerToggle =>
        HasConfiguredDefaultUrl && !string.IsNullOrWhiteSpace(CloudBaseUrl);

    public string CloudServerToggleText => IsServerOptionsExpanded
        ? "Ẩn tùy chọn máy chủ Cloud Relay"
        : $"Máy chủ Cloud Relay: {CloudBaseUrl} (Thay đổi)";

    public string ConnectionStateText =>
        !IsCloudEnabled ? "Chưa bật"
        : IsLinked ? "Đã ghép nối"
        : HasActivePairing ? "Chờ ghép nối"
        : "Chờ tạo mã";

    private static bool AllowInsecureDevelopmentEndpoints =>
#if DEBUG
        true;
#else
        false;
#endif

    partial void OnIsBusyChanged(bool value) => NotifyStateChanged();

    partial void OnConsentAcceptedChanged(bool value) => NotifyStateChanged();

    partial void OnActivitySharingConsentChanged(bool value)
    {
        OnPropertyChanged(nameof(ActivitySharingStatusText));
        OnPropertyChanged(nameof(ActivitySharingButtonText));
    }

    partial void OnScreenSnapshotConsentChanged(bool value)
    {
        OnPropertyChanged(nameof(ScreenSnapshotButtonText));
        OnPropertyChanged(nameof(SnapshotConsentStatusText));
    }

    partial void OnWebcamSnapshotConsentChanged(bool value)
    {
        OnPropertyChanged(nameof(WebcamSnapshotButtonText));
        OnPropertyChanged(nameof(SnapshotConsentStatusText));
    }

    partial void OnTrustedSnapshotDevicesChanged(IReadOnlyList<TrustedSnapshotDeviceDto> value)
    {
        OnPropertyChanged(nameof(HasTrustedSnapshotDevices));
        OnPropertyChanged(nameof(HasSnapshotKeyConflict));
    }

    partial void OnIsCloudEnabledChanged(bool value) => NotifyStateChanged();

    partial void OnIsLinkedChanged(bool value) => NotifyStateChanged();

    partial void OnHasActivePairingChanged(bool value) => NotifyStateChanged();

    partial void OnIsPairingExpiredChanged(bool value) => NotifyStateChanged();

    partial void OnPairingCodeChanged(string value) => NotifyStateChanged();

    partial void OnQrImageChanged(ImageSource? value) => NotifyStateChanged();

    partial void OnStatusMessageChanged(string value) => OnPropertyChanged(nameof(HasStatusMessage));

    partial void OnLastErrorTextChanged(string value) => OnPropertyChanged(nameof(HasLastError));

    partial void OnLicenseSchoolNameTextChanged(string value) => OnPropertyChanged(nameof(HasLicenseSchoolName));

    partial void OnLicenseWarningTextChanged(string value) => OnPropertyChanged(nameof(HasLicenseWarning));

    partial void OnCloudBaseUrlChanged(string value) => NotifyCloudServerState();

    partial void OnIsServerOptionsExpandedChanged(bool value) => NotifyCloudServerState();

    private void NotifyCloudServerState()
    {
        OnPropertyChanged(nameof(IsInsecureUrl));
        OnPropertyChanged(nameof(ShowCloudServerEditor));
        OnPropertyChanged(nameof(ShowCloudServerToggle));
        OnPropertyChanged(nameof(CloudServerToggleText));
    }

    public void HandleWindowOpened()
    {
        _windowOpen = true;
        _lastPollAtUtc = null;
    }

    public void HandleWindowClosed()
    {
        _operationGeneration++;
        _windowOpen = false;
        _sectionVisible = false;
        _lastPollAtUtc = null;

        // The pairing code is short lived, but nothing sensitive should stay in
        // memory once the card is gone; it is restored by the next snapshot.
        ClearPairing();
        IsServerOptionsExpanded = false;
        ShowUnlinkConfirm = false;
        DeleteCloudData = false;
        DeleteConfirmation = string.Empty;
        SetStatus(string.Empty, false);
    }

    public void SetSectionVisible(bool visible)
    {
        if (_sectionVisible == visible)
            return;

        _sectionVisible = visible;
        if (visible)
            _lastPollAtUtc = null;
    }

    /// <summary>Called by the window timer; polls only while the card is open and pending.</summary>
    public void HandleTick()
    {
        if (!_windowOpen || !_sectionVisible)
            return;

        if (_pairingExpiresAtUtc is not null)
            UpdatePairingState();

        if (!IsCloudEnabled || (IsLinked && !HasActivePairing) || _refreshing || IsBusy)
            return;

        var now = _timeProvider.GetUtcNow();
        if (_lastPollAtUtc is { } last && now - last < PairingPollInterval)
            return;

        _lastPollAtUtc = now;
        _ = PollAsync();
    }

    public Task RefreshAsync() => RefreshCoreAsync(showBusy: false);

    [RelayCommand]
    private async Task RefreshStatusAsync() => await RefreshCoreAsync(showBusy: true);

    [RelayCommand]
    private async Task EnableAsync() => await StartPairingAsync();

    [RelayCommand]
    private async Task CreateNewPairingAsync() => await StartPairingAsync();

    [RelayCommand]
    private void ToggleServerOptions() => IsServerOptionsExpanded = !IsServerOptionsExpanded;

    [RelayCommand]
    private void SyncNow()
    {
        _notifier.NotifyNewEvent();
        SetStatus("Đã yêu cầu đồng bộ ngay. Sự kiện sẽ được gửi khi có mạng.", false);
    }

    [RelayCommand]
    private void CopyPairingCode()
    {
        if (string.IsNullOrEmpty(PairingCode))
            return;

        var copied = _clipboard.TrySetText(PairingCode);
        SetStatus(
            copied
                ? "Đã sao chép mã ghép nối."
                : "Không thể sao chép tự động. Hãy chọn mã và sao chép thủ công.",
            !copied);
    }

    [RelayCommand]
    private async Task ToggleActivitySharingAsync()
    {
        if (IsBusy || !IsLinked)
            return;

        var enable = !ActivitySharingConsent;
        var generation = ++_operationGeneration;
        IsBusy = true;

        try
        {
            await _links.SetActivitySharingAsync(enable).ConfigureAwait(true);
            if (generation != _operationGeneration)
                return;

            ActivitySharingConsent = enable;
            SetStatus(
                enable
                    ? "Đã bật chia sẻ hoạt động chi tiết. Tên ứng dụng và trang web sẽ được gửi khi có phiên học mới."
                    : "Đã tắt chia sẻ hoạt động chi tiết. Dữ liệu đã gửi trước đó không bị xóa.",
                false);
            await RefreshCoreAsync(showBusy: false, expectedGeneration: generation).ConfigureAwait(true);
        }
        catch (ParentAuthorizationException)
        {
            SetStatus(SessionExpiredMessage, true);
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Cloud, "Changing cloud activity sharing failed.", ex);
            SetStatus("Không thể thay đổi chia sẻ hoạt động lúc này. Vui lòng thử lại.", true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private Task ToggleScreenSnapshotConsentAsync() =>
        UpdateSnapshotConsentAsync(!ScreenSnapshotConsent, WebcamSnapshotConsent);

    [RelayCommand]
    private Task ToggleWebcamSnapshotConsentAsync() =>
        UpdateSnapshotConsentAsync(ScreenSnapshotConsent, !WebcamSnapshotConsent);

    private async Task UpdateSnapshotConsentAsync(bool screenEnabled, bool webcamEnabled)
    {
        if (IsBusy || !IsLinked)
            return;

        var generation = ++_operationGeneration;
        IsBusy = true;

        try
        {
            await _links.SetSnapshotConsentAsync(screenEnabled, webcamEnabled).ConfigureAwait(true);
            if (generation != _operationGeneration)
                return;

            ScreenSnapshotConsent = screenEnabled;
            WebcamSnapshotConsent = webcamEnabled;
            SetStatus(
                (screenEnabled || webcamEnabled)
                    ? "Đã cập nhật quyền Xem nhanh E2EE. Chỉ hoạt động trong khung giờ đang bật Bảo vệ và luôn thông báo minh bạch cho học sinh."
                    : "Đã tắt toàn bộ quyền Xem nhanh màn hình và webcam từ xa.",
                false);
            await RefreshCoreAsync(showBusy: false, expectedGeneration: generation).ConfigureAwait(true);
        }
        catch (ParentAuthorizationException)
        {
            SetStatus(SessionExpiredMessage, true);
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Cloud, "Changing remote live snapshot consent failed.", ex);
            SetStatus("Không thể thay đổi quyền Xem nhanh lúc này. Vui lòng thử lại.", true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ApproveTrustedDeviceKeyAsync(Guid deviceId)
    {
        if (IsBusy || !IsLinked || deviceId == Guid.Empty)
            return;

        var generation = ++_operationGeneration;
        IsBusy = true;
        SetStatus("Đang phê duyệt khóa mã hóa X25519 mới cho điện thoại...", false);

        try
        {
            await _links.ApproveTrustedSnapshotKeyAsync(deviceId).ConfigureAwait(true);
            if (generation != _operationGeneration)
                return;

            SetStatus("Đã phê duyệt và ghim khóa mã hóa đầu-cuối mới cho thiết bị điện thoại.", false);
            await RefreshCoreAsync(showBusy: false, expectedGeneration: generation).ConfigureAwait(true);
        }
        catch (ParentAuthorizationException)
        {
            SetStatus(SessionExpiredMessage, true);
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Cloud, "Approving rotated snapshot public key failed.", ex);
            SetStatus($"Không thể phê duyệt khóa mã hóa: {ex.Message}", true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void OpenUnlinkConfirm()
    {
        DeleteConfirmation = string.Empty;
        DeleteCloudData = false;
        ShowUnlinkConfirm = true;
    }

    [RelayCommand]
    private void CancelUnlink()
    {
        ShowUnlinkConfirm = false;
        DeleteCloudData = false;
        DeleteConfirmation = string.Empty;
    }

    [RelayCommand]
    private void OpenPrivacyNotice() => PrivacyNoticeRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private async Task RefreshLicenseAsync()
    {
        if (IsBusy || !IsLinked || _licenseEntitlements is null)
            return;

        var generation = ++_operationGeneration;
        IsBusy = true;
        SetStatus("Đang làm mới chứng chỉ bản quyền từ Cloud...", false);

        try
        {
            var license = await _licenseEntitlements.RefreshFromCloudAsync().ConfigureAwait(true);
            if (generation != _operationGeneration)
                return;

            ApplyLicenseSnapshot(license);
            if (license.State == LocalLicenseState.TamperedOrInvalid)
            {
                SetStatus(
                    "Chứng chỉ bản quyền hiện không hợp lệ hoặc đồng hồ hệ thống bị lệch. Vui lòng kiểm tra giờ máy tính rồi thử làm mới lại.",
                    true);
            }
            else
            {
                SetStatus(
                    license.IsProActive
                        ? $"Đã làm mới bản quyền thành công: {license.PlanDisplayNameVi}."
                        : "Đã kiểm tra bản quyền. Gia đình có thể mua gói Cá nhân hoặc nhập Mã Nhà trường trên ứng dụng điện thoại.",
                    false);
            }
        }
        catch (CloudSyncException ex)
        {
            _logger.Warning(LogCategories.Cloud, $"Manual license refresh failed ('{ex.Code}').");
            SetStatus($"Không kết nối được Cloud để làm mới ({ex.Message}). Máy vẫn giữ chứng chỉ ngoại tuyến hiện có.", true);
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Cloud, "Manual license refresh failed unexpectedly.", ex);
            SetStatus("Không thể làm mới bản quyền lúc này. Vui lòng thử lại sau.", true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task UnlinkAsync()
    {
        if (IsBusy)
            return;

        var deleteCloudData = DeleteCloudData;
        if (deleteCloudData
            && !string.Equals(
                DeleteConfirmation?.Trim(),
                DeleteConfirmationWord,
                StringComparison.Ordinal))
        {
            SetStatus($"Gõ đúng “{DeleteConfirmationWord}” để xác nhận xóa dữ liệu cloud.", true);
            return;
        }

        var generation = ++_operationGeneration;
        IsBusy = true;
        SetStatus(
            deleteCloudData
                ? "Đang ngắt kết nối và xóa dữ liệu cloud..."
                : "Đang ngắt kết nối cloud...",
            false);

        try
        {
            await _links.UnlinkAsync(deleteCloudData).ConfigureAwait(true);

            ResetAfterUnlink();
            SetStatus(
                deleteCloudData
                    ? "Đã ngắt kết nối và xóa dữ liệu cloud. Dữ liệu học tập trên máy này không bị ảnh hưởng."
                    : "Đã ngắt kết nối cloud. Dữ liệu học tập trên máy này không bị ảnh hưởng.",
                false);

            await RefreshCoreAsync(showBusy: false, expectedGeneration: generation).ConfigureAwait(true);
        }
        catch (ParentAuthorizationException)
        {
            ShowUnlinkConfirm = false;
            SetStatus(SessionExpiredMessage, true);
        }
        catch (CloudSyncException ex)
        {
            // The link stays intact so the parent can retry the remote revoke.
            _logger.Warning(
                LogCategories.Cloud,
                $"Cloud unlink failed ('{ex.Code}'); the link was kept for retry.");
            SetStatus(ex.Message, true);
            await RefreshCoreAsync(showBusy: false, expectedGeneration: generation).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Cloud, "Cloud unlink failed unexpectedly.", ex);
            SetStatus("Không thể ngắt kết nối cloud lúc này. Vui lòng thử lại.", true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task StartPairingAsync()
    {
        if (IsBusy)
            return;

        if (!ConsentAccepted)
        {
            SetStatus(
                "Tick đồng ý gửi dữ liệu tổng hợp qua cloud trước khi bật kết nối.",
                true);
            return;
        }

        if (!CloudUrlPolicy.TryNormalize(
                CloudBaseUrl,
                AllowInsecureDevelopmentEndpoints,
                out var baseUrl,
                out var urlError))
        {
            IsServerOptionsExpanded = true;
            SetStatus(urlError ?? "Địa chỉ cloud không hợp lệ.", true);
            return;
        }

        var desktopName = DesktopName?.Trim() ?? string.Empty;
        if (desktopName.Length == 0)
        {
            SetStatus("Nhập tên cho máy này để điện thoại nhận ra khi ghép nối.", true);
            return;
        }

        if (desktopName.Length > 128)
        {
            SetStatus("Tên máy tối đa 128 ký tự.", true);
            return;
        }

        var generation = ++_operationGeneration;
        IsBusy = true;
        SetStatus("Đang tạo mã ghép nối...", false);

        try
        {
            var snapshot = await _links.GetStatusAsync().ConfigureAwait(true);
            if (generation != _operationGeneration)
                return;

            if (!snapshot.HasConsent)
                await _links.AcceptConsentAsync().ConfigureAwait(true);
            if (generation != _operationGeneration)
                return;

            var pairing = await _links
                .EnableAsync(new CloudLinkOptions(baseUrl!.ToString().TrimEnd('/'), desktopName))
                .ConfigureAwait(true);
            if (generation != _operationGeneration)
                return;

            IsCloudEnabled = true;
            IsLinked = snapshot.IsLinked;
            ConsentAccepted = true;
            CloudBaseUrl = pairing.CloudBaseUrl;
            ApplyPairing(pairing);
            _lastPollAtUtc = _timeProvider.GetUtcNow();

            SetStatus(
                "Đã tạo mã ghép nối. Mở ứng dụng “EduFocus Phụ huynh” trên điện thoại để hoàn tất.",
                false);
        }
        catch (ParentAuthorizationException)
        {
            SetStatus(SessionExpiredMessage, true);
        }
        catch (ArgumentException ex)
        {
            SetStatus(ex.Message, true);
        }
        catch (InvalidOperationException ex)
        {
            SetStatus(ex.Message, true);
        }
        catch (CloudSyncException ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Creating the cloud pairing session failed with code '{ex.Code}'.");
            SetStatus(ex.Message, true);
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Cloud, "Creating the cloud pairing session failed unexpectedly.", ex);
            SetStatus(
                "Không thể bật kết nối cloud lúc này. Kiểm tra kết nối mạng rồi thử lại.",
                true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task RefreshCoreAsync(bool showBusy, long? expectedGeneration = null)
    {
        if (showBusy)
        {
            if (IsBusy)
                return;

            IsBusy = true;
        }

        var generation = expectedGeneration ?? _operationGeneration;
        try
        {
            var snapshot = await _links.GetStatusAsync().ConfigureAwait(true);
            var outboxStatus = _outbox is not null
                ? await _outbox.GetStatusAsync().ConfigureAwait(true)
                : null;
            var licenseStatus = _licenseEntitlements is not null
                ? await _licenseEntitlements.GetCurrentStatusAsync().ConfigureAwait(true)
                : null;
            if (generation != _operationGeneration)
                return;

            ApplySnapshot(snapshot, outboxStatus, licenseStatus);
        }
        catch (Exception ex)
        {
            if (generation != _operationGeneration)
                return;

            if (showBusy)
            {
                _logger.Error(LogCategories.Cloud, "Could not read the cloud link status.", ex);
                SetStatus("Không thể đọc trạng thái kết nối cloud lúc này. Vui lòng thử lại.", true);
            }
            else
            {
                _logger.Warning(
                    LogCategories.Cloud,
                    $"Could not refresh the cloud link status ({ex.GetType().Name}).");
            }
        }
        finally
        {
            if (showBusy)
                IsBusy = false;
        }
    }

    private async Task PollAsync()
    {
        if (_refreshing || IsBusy)
            return;

        var generation = _operationGeneration;
        _refreshing = true;
        try
        {
            await RefreshCoreAsync(showBusy: false, expectedGeneration: generation).ConfigureAwait(true);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void ApplySnapshot(
        CloudLinkStatusSnapshot snapshot,
        CloudOutboxStatus? outboxStatus = null,
        LocalLicenseStatusSnapshot? licenseStatus = null)
    {
        IsCloudEnabled = snapshot.IsEnabled;
        IsLinked = snapshot.IsLinked;
        ActivitySharingConsent = snapshot.HasActivitySharingConsent;
        ScreenSnapshotConsent = snapshot.HasScreenSnapshotConsent;
        WebcamSnapshotConsent = snapshot.HasWebcamSnapshotConsent;
        TrustedSnapshotDevices = snapshot.TrustedSnapshotDevices ?? [];

        if (snapshot.HasConsent)
            ConsentAccepted = true;

        if (!string.IsNullOrWhiteSpace(snapshot.CloudBaseUrl))
            CloudBaseUrl = snapshot.CloudBaseUrl!;

        if (snapshot.ActivePairing is { } pairing)
        {
            ApplyPairing(pairing);
        }
        else if (snapshot.IsLinked || !snapshot.IsEnabled)
        {
            ClearPairing();
        }

        LinkedDeviceText = BuildDeviceText(snapshot);
        LinkedSinceText = FormatLocal(snapshot.LinkedAtUtc, "Chưa ghép nối.");
        LastSyncText = FormatLocal(snapshot.LastSyncAtUtc, "Chưa đồng bộ lần nào.");
        PendingEventsText = BuildPendingEventsText(snapshot, outboxStatus);
        LastErrorText = snapshot.LastError ?? string.Empty;
        if (licenseStatus is not null)
            ApplyLicenseSnapshot(licenseStatus);

        UpdatePairingState();
    }

    private void ApplyLicenseSnapshot(LocalLicenseStatusSnapshot license)
    {
        LicensePlanText = license.PlanDisplayNameVi;
        LicenseBadgeText = license.State switch
        {
            LocalLicenseState.Active => "Đang hoạt động",
            LocalLicenseState.GracePeriod => "Gia hạn ngoại tuyến",
            LocalLicenseState.UnlinkedFree => "Miễn phí cục bộ",
            LocalLicenseState.TamperedOrInvalid => "Cần xác thực lại",
            _ => "Chưa kích hoạt Pro"
        };

        LicenseSchoolNameText = !string.IsNullOrWhiteSpace(license.SchoolOrganizationName)
            ? $"Đơn vị cấp suất: {license.SchoolOrganizationName}"
            : string.Empty;

        LicenseExpiryText = license.State switch
        {
            LocalLicenseState.Active or LocalLicenseState.GracePeriod =>
                $"Hạn gói: {FormatLocal(license.SubscriptionExpiresAtUtc, "Không giới hạn")} · Chứng chỉ ngoại tuyến đến: {FormatLocal(license.LeaseExpiresAtUtc, "Chưa cấp")}",
            LocalLicenseState.UnlinkedFree =>
                "Bảo vệ Web/Chatbot AI & Lịch học cục bộ hoạt động không giới hạn thời gian.",
            _ =>
                "Mở ứng dụng EduFocus Phụ huynh trên điện thoại để đăng ký Gói Gia đình hoặc nhập Mã Tập thể Nhà trường."
        };

        LicenseEntitlementsText = BuildEntitlementsText(license);

        LicenseWarningText = license.State switch
        {
            LocalLicenseState.GracePeriod =>
                "Đang trong thời gian ân hạn ngoại tuyến (72 giờ). Hãy kết nối mạng để tự động gia hạn chứng chỉ.",
            LocalLicenseState.TamperedOrInvalid =>
                "Chứng chỉ bản quyền cục bộ không hợp lệ hoặc giờ hệ thống bị lùi. Nhấn “Làm mới bản quyền” để đồng bộ lại.",
            _ => string.Empty
        };
    }

    private static string BuildEntitlementsText(LocalLicenseStatusSnapshot license)
    {
        if (!license.IsProActive)
        {
            return "Đang bật: Chặn Web/Chatbot AI, Lịch học tự động, Chế độ Phụ huynh PIN & Giám sát tư thế cơ bản.";
        }

        var unlocked = new List<string>();
        if (license.HasEntitlement(DesktopEntitlementCodes.AdvancedAttentionAi))
            unlocked.Add("AI Ánh mắt & Ngáp");
        if (license.HasEntitlement(DesktopEntitlementCodes.LiveSnapshot))
            unlocked.Add("Xem nhanh E2EE");
        if (license.HasEntitlement(DesktopEntitlementCodes.RemoteControl))
            unlocked.Add("Điều khiển từ xa");
        if (license.HasEntitlement(DesktopEntitlementCodes.ExtendedReports))
            unlocked.Add("Báo cáo mở rộng");

        return unlocked.Count > 0
            ? $"Đã mở khóa Pro: {string.Join(", ", unlocked)}."
            : "Đã kích hoạt bản quyền.";
    }

    private static string BuildPendingEventsText(
        CloudLinkStatusSnapshot snapshot,
        CloudOutboxStatus? outboxStatus)
    {
        var pendingCount = Math.Max(0, outboxStatus?.PendingCount ?? 0);
        var failedCount = Math.Max(0, outboxStatus?.FailedCount ?? 0);
        var failedSuffix = failedCount > 0
            ? FormattableString.Invariant($" ({failedCount} lỗi bị từ chối)")
            : string.Empty;

        if (!snapshot.RemoteStatusChecked)
        {
            if (pendingCount > 0 || failedCount > 0)
            {
                return FormattableString.Invariant(
                    $"Trên máy: {pendingCount} sự kiện chờ gửi{failedSuffix} · Máy chủ: không kiểm tra được.");
            }

            return snapshot.IsLinked
                ? "Không kiểm tra được máy chủ."
                : "Không có sự kiện chờ gửi.";
        }

        if (pendingCount == 0 && failedCount == 0 && snapshot.PendingSyncEvents == 0)
            return "Không có sự kiện chờ gửi.";

        return FormattableString.Invariant(
            $"Trên máy: {pendingCount} chờ gửi{failedSuffix} · Máy chủ: {snapshot.PendingSyncEvents} đang xử lý.");
    }

    private void ApplyPairing(CloudPairingInfo pairing)
    {
        if (_qrSessionId != pairing.SessionId)
        {
            _qrSessionId = pairing.SessionId;
            QrImage = CloudQrCode.TryRender(pairing.QrPayload);
        }

        PairingCode = pairing.Code;
        _pairingExpiresAtUtc = pairing.ExpiresAtUtc;
        UpdatePairingState();
    }

    private void ClearPairing()
    {
        _qrSessionId = null;
        _pairingExpiresAtUtc = null;
        PairingCode = string.Empty;
        QrImage = null;
        UpdatePairingState();
    }

    private void UpdatePairingState()
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var remaining = _pairingExpiresAtUtc is { } expires ? expires - now : (TimeSpan?)null;
        var active = remaining is { } value && value > TimeSpan.Zero;

        HasActivePairing = active;
        IsPairingExpired = HasPairingMaterial && IsCloudEnabled && !IsLinked && !active;
        PairingCountdown = remaining switch
        {
            null => string.Empty,
            { } left when left > TimeSpan.Zero =>
                $"Mã hết hạn sau {FormatRemaining(left)}.",
            _ => "Mã ghép nối đã hết hạn."
        };
    }

    private void ResetAfterUnlink()
    {
        ShowUnlinkConfirm = false;
        DeleteCloudData = false;
        DeleteConfirmation = string.Empty;
        ClearPairing();
        IsLinked = false;
        IsCloudEnabled = false;
        ActivitySharingConsent = false;
        ScreenSnapshotConsent = false;
        WebcamSnapshotConsent = false;
        TrustedSnapshotDevices = [];
        LinkedDeviceText = "Chưa có điện thoại nào được ghép nối.";
        LinkedSinceText = "Chưa ghép nối.";
        LastSyncText = "Chưa đồng bộ lần nào.";
        PendingEventsText = "Không có sự kiện chờ gửi.";
        LastErrorText = string.Empty;
        LicensePlanText = "Bảo vệ cục bộ Miễn phí (Chưa ghép nối Cloud)";
        LicenseBadgeText = "Miễn phí cục bộ";
        LicenseSchoolNameText = string.Empty;
        LicenseExpiryText = "Bảo vệ Web/Chatbot AI & Lịch học cục bộ không giới hạn thời gian.";
        LicenseEntitlementsText = "Chặn Web/Chatbot AI, Lịch học tự động, Chế độ Phụ huynh PIN & Giám sát tư thế cơ bản.";
        LicenseWarningText = string.Empty;
    }

    private void NotifyStateChanged()
    {
        OnPropertyChanged(nameof(IsNotBusy));
        OnPropertyChanged(nameof(CanEnable));
        OnPropertyChanged(nameof(CanCreateNewPairing));
        OnPropertyChanged(nameof(ShowEnablePanel));
        OnPropertyChanged(nameof(ShowPairingPanel));
        OnPropertyChanged(nameof(ShowLinkedPanel));
        OnPropertyChanged(nameof(HasPairingMaterial));
        OnPropertyChanged(nameof(ShowPairingMaterial));
        OnPropertyChanged(nameof(ShowPairingPrompt));
        OnPropertyChanged(nameof(ConnectionStateText));
        OnPropertyChanged(nameof(CanToggleActivitySharing));
        OnPropertyChanged(nameof(CanToggleSnapshotConsent));
        OnPropertyChanged(nameof(CanRefreshLicense));
    }

    private static string BuildDeviceText(CloudLinkStatusSnapshot snapshot)
    {
        var phones = snapshot.Devices
            .Where(device => !device.IsRevoked
                && device.Kind.Equals(DesktopKind, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (phones.Count > 0)
        {
            return string.Join(
                ", ",
                phones.Select(device => $"{device.Name} ({PlatformLabel(device.Platform)})"));
        }

        return snapshot.RemoteStatusChecked
            ? "Chưa có điện thoại nào được ghép nối."
            : "Chưa đọc được danh sách thiết bị từ máy chủ cloud.";
    }

    private static string PlatformLabel(string platform) =>
        platform.Trim().ToLowerInvariant() switch
        {
            "android" => "Android",
            "ios" => "iOS",
            "windows" => "Windows",
            "" => "không rõ nền tảng",
            _ => platform.Trim()
        };

    private static string FormatRemaining(TimeSpan remaining) =>
        FormattableString.Invariant(
            $"{(int)remaining.TotalMinutes:00}:{remaining.Seconds:00}");

    private static string FormatLocal(DateTime? utc, string empty)
    {
        if (utc is not { } value)
            return empty;

        var local = DateTime.SpecifyKind(value, DateTimeKind.Utc).ToLocalTime();
        return local.ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture);
    }

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        StatusIsError = isError;
    }
}
