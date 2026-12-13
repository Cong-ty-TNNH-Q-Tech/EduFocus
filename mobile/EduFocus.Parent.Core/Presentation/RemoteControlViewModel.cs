using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Devices;
using EduFocus.Cloud.Contracts.Protection;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Core.Settings;

namespace EduFocus.Parent.Core.Presentation;

public sealed record DesktopTargetOption(
    Guid Id,
    string Name,
    bool IsSelected);

public sealed partial class RemoteControlViewModel(
    IParentDataService data,
    ParentDataCache cache,
    AppState appState,
    SessionExpiryService session,
    Func<DateTimeOffset>? clock = null,
    IRemoteProtectionAuthService? protectionAuth = null,
    Func<TimeSpan, CancellationToken, Task>? delay = null,
    IFamilyAdminService? familyAdmin = null,
    ParentSettingsStore? settings = null) : ObservableObject
{
    public static readonly TimeSpan DesktopOnlineThreshold = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan CommandPollInterval = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan CommandPollTimeout = TimeSpan.FromSeconds(30);
    public const int MaxCommandPollAttempts = 15;

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private CancellationTokenSource? _rateLimitCts;
    private CancellationTokenSource? _activeLoadCts;
    private long _loadGeneration;
    private RemoteCommandKind? _lastFailedCommandKind;
    private Guid? _displayedFamilyId;
    private Guid? _selectedDesktopDeviceId;
    private bool _isAuthorizingCommand;

    [ObservableProperty] private IReadOnlyList<DesktopTargetOption> _availableDesktops = [];

    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isRefreshing;
    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private bool _isShowingCachedData;
    [ObservableProperty] private string _cachedBannerText = string.Empty;
    [ObservableProperty] private bool _hasProtectionCard;
    [ObservableProperty] private Guid _targetDesktopDeviceId;
    [ObservableProperty] private string _desktopDisplayName = "Máy tính học sinh";
    [ObservableProperty] private bool? _isProtectionEnabled;
    [ObservableProperty] private string _protectionStatusText = "Chưa rõ";
    [ObservableProperty] private string _protectionSourceText = "Chưa nhận trạng thái từ máy tính";
    [ObservableProperty] private string _protectionUpdatedText = "Chưa có thời gian cập nhật";
    [ObservableProperty] private bool _isDesktopOnline;
    [ObservableProperty] private string _desktopPresenceText = "Máy tính chưa kết nối";
    [ObservableProperty] private bool _isCommandInFlight;
    [ObservableProperty] private string _commandStatusMessage = string.Empty;
    [ObservableProperty] private string _commandSuccessMessage = string.Empty;
    [ObservableProperty] private string _commandErrorMessage = string.Empty;
    [ObservableProperty] private bool _canRetryCommand;
    [ObservableProperty] private int _rateLimitRemainingSeconds;

    public bool HasMultipleDesktops => AvailableDesktops.Count > 1;

    public bool HasError => ErrorMessage.Length > 0;

    public bool IsProtectionActive => IsProtectionEnabled == true;

    public bool IsProtectionOff => IsProtectionEnabled == false;

    public bool IsProtectionUnknown => IsProtectionEnabled is null;

    public bool IsToggleTargetDisable => IsProtectionEnabled == true;

    public bool HasCommandStatus => CommandStatusMessage.Length > 0;

    public bool HasCommandSuccess => CommandSuccessMessage.Length > 0;

    public bool HasCommandError => CommandErrorMessage.Length > 0;

    public bool CanSendProtectionCommand =>
        appState.IsLinked
        && !IsCommandInFlight
        && !_isAuthorizingCommand
        && RateLimitRemainingSeconds <= 0
        && TargetDesktopDeviceId != Guid.Empty;

    public bool CanOpenLiveSnapshot =>
        appState.IsLinked
        && !IsCommandInFlight
        && TargetDesktopDeviceId != Guid.Empty;

    public event Action<Guid, string>? LiveSnapshotRequested;

    public string ToggleButtonText =>
        IsCommandInFlight
            ? "Đang gửi lệnh…"
            : RateLimitRemainingSeconds > 0
                ? $"Thử lại sau {RateLimitRemainingSeconds} giây"
                : IsProtectionEnabled == true
                    ? "Tắt bảo vệ"
                    : "Bật bảo vệ";

    public string ProtectionAccessibilityDescription =>
        $"Bảo vệ trên {DesktopDisplayName}: {ProtectionStatusText}. {ProtectionSourceText}. {DesktopPresenceText}. {ProtectionUpdatedText}.";

    public string ToggleButtonAccessibilityDescription =>
        IsCommandInFlight
            ? "Đang gửi lệnh điều khiển từ xa tới máy tính"
            : IsProtectionEnabled == true
                ? $"Tắt bảo vệ từ xa trên {DesktopDisplayName}. Tạm ngưng chặn web giải trí và chatbot AI; yêu cầu xác thực sinh trắc học hoặc khóa thiết bị"
                : $"Bật bảo vệ từ xa trên {DesktopDisplayName}";

    partial void OnAvailableDesktopsChanged(IReadOnlyList<DesktopTargetOption> value) =>
        OnPropertyChanged(nameof(HasMultipleDesktops));

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    partial void OnIsProtectionEnabledChanged(bool? value) => NotifyProtectionComputedProperties();

    partial void OnTargetDesktopDeviceIdChanged(Guid value) => NotifyProtectionComputedProperties();

    partial void OnDesktopDisplayNameChanged(string value) => NotifyProtectionComputedProperties();

    partial void OnProtectionStatusTextChanged(string value) =>
        OnPropertyChanged(nameof(ProtectionAccessibilityDescription));

    partial void OnProtectionSourceTextChanged(string value) =>
        OnPropertyChanged(nameof(ProtectionAccessibilityDescription));

    partial void OnProtectionUpdatedTextChanged(string value) =>
        OnPropertyChanged(nameof(ProtectionAccessibilityDescription));

    partial void OnDesktopPresenceTextChanged(string value) =>
        OnPropertyChanged(nameof(ProtectionAccessibilityDescription));

    partial void OnIsCommandInFlightChanged(bool value) => NotifyProtectionComputedProperties();

    partial void OnRateLimitRemainingSecondsChanged(int value) => NotifyProtectionComputedProperties();

    partial void OnCommandStatusMessageChanged(string value) =>
        OnPropertyChanged(nameof(HasCommandStatus));

    partial void OnCommandSuccessMessageChanged(string value) =>
        OnPropertyChanged(nameof(HasCommandSuccess));

    partial void OnCommandErrorMessageChanged(string value) =>
        OnPropertyChanged(nameof(HasCommandError));

    public async Task LoadAsync()
    {
        if ((IsLoading || IsRefreshing) && IsDisplayedFamilyCurrent())
            return;

        await LoadCoreAsync(refresh: false);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsLoading && IsDisplayedFamilyCurrent())
        {
            IsRefreshing = false;
            return;
        }

        await LoadCoreAsync(refresh: true);
    }

    [RelayCommand]
    private async Task SelectDesktopAsync(Guid deviceId)
    {
        if (deviceId == Guid.Empty || IsCommandInFlight || _isAuthorizingCommand)
            return;

        if (_selectedDesktopDeviceId == deviceId && TargetDesktopDeviceId == deviceId)
            return;

        _selectedDesktopDeviceId = deviceId;
        UpdateDesktopPickerSelection(deviceId);
        await LoadCoreAsync(refresh: true);
    }

    public void HandleDeviceRevoked(Guid revokedDeviceId, IReadOnlyList<DeviceDto>? allDevices = null)
    {
        cache.RemoveProtectionState(revokedDeviceId);

        if (allDevices is not null)
        {
            var activeDesktops = ExtractActiveDesktops(allDevices);
            if (activeDesktops.Count == 0)
            {
                _selectedDesktopDeviceId = null;
                AvailableDesktops = [];
                appState.DesktopName = null;
                if (settings is not null)
                    settings.DesktopName = null;
                ResetProtectionCard();
                return;
            }

            var nextSelected = _selectedDesktopDeviceId is { } current
                && current != revokedDeviceId
                && activeDesktops.Any(d => d.Id == current)
                    ? current
                    : activeDesktops[0].Id;
            _selectedDesktopDeviceId = nextSelected;
            AvailableDesktops = activeDesktops
                .Select(d => new DesktopTargetOption(d.Id, d.Name, d.Id == nextSelected))
                .ToList();

            var chosen = activeDesktops.First(d => d.Id == nextSelected);
            appState.DesktopName = chosen.Name;
            if (settings is not null)
                settings.DesktopName = chosen.Name;

            if (TargetDesktopDeviceId == revokedDeviceId)
            {
                ResetProtectionCard();
                _ = LoadCoreAsync(refresh: true);
            }

            return;
        }

        if (_selectedDesktopDeviceId == revokedDeviceId || TargetDesktopDeviceId == revokedDeviceId)
        {
            _selectedDesktopDeviceId = null;
            ResetProtectionCard();
            _ = LoadCoreAsync(refresh: true);
        }
    }

    [RelayCommand]
    private async Task ToggleProtectionAsync()
    {
        var targetKind = IsProtectionEnabled == true
            ? RemoteCommandKind.DisableProtection
            : RemoteCommandKind.EnableProtection;

        await ExecuteProtectionCommandAsync(targetKind);
    }

    [RelayCommand]
    private async Task RetryProtectionAsync()
    {
        var targetKind = _lastFailedCommandKind
            ?? (IsProtectionEnabled == true
                ? RemoteCommandKind.DisableProtection
                : RemoteCommandKind.EnableProtection);

        await ExecuteProtectionCommandAsync(targetKind);
    }

    [RelayCommand]
    private void OpenLiveSnapshot()
    {
        if (!CanOpenLiveSnapshot)
            return;

        LiveSnapshotRequested?.Invoke(TargetDesktopDeviceId, DesktopDisplayName);
    }

    private async Task LoadCoreAsync(bool refresh)
    {
        var generation = ++_loadGeneration;
        CancelSafely(_activeLoadCts);
        using var loadCts = new CancellationTokenSource();
        _activeLoadCts = loadCts;
        var effectiveToken = loadCts.Token;

        if (refresh)
        {
            IsLoading = false;
            IsRefreshing = true;
        }
        else
        {
            IsRefreshing = false;
            IsLoading = true;
        }

        var zone = FamilyCalendar.Resolve(appState.TimeZone);
        var now = Now();
        ErrorMessage = string.Empty;
        Guid? familyId = null;

        try
        {
            if (!appState.IsLinked)
            {
                _displayedFamilyId = null;
                _selectedDesktopDeviceId = null;
                AvailableDesktops = [];
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                CancelRateLimitCountdown();
                ResetProtectionCard();
                return;
            }

            familyId = appState.FamilyId;
            if (_displayedFamilyId != familyId)
            {
                _displayedFamilyId = familyId;
                _selectedDesktopDeviceId = null;
                AvailableDesktops = [];
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                CancelRateLimitCountdown();
                ResetProtectionCard();
            }

            var noActiveDesktopOnServer = await RefreshAvailableDesktopsBestEffortAsync(effectiveToken);
            if (generation != _loadGeneration)
                return;

            if (noActiveDesktopOnServer)
            {
                cache.RemoveProtectionState();
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                ResetProtectionCard();
                return;
            }

            var requestedDeviceId = _selectedDesktopDeviceId;
            var protectionOutcome = await TryLoadProtectionStateAsync(requestedDeviceId, effectiveToken);
            if (generation != _loadGeneration)
                return;

            if (!appState.IsLinked || appState.FamilyId != familyId)
            {
                _displayedFamilyId = appState.IsLinked ? appState.FamilyId : null;
                _selectedDesktopDeviceId = null;
                AvailableDesktops = [];
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                ResetProtectionCard();
                return;
            }

            if (protectionOutcome.UnauthorizedException is { } authEx)
                throw authEx;

            if (protectionOutcome.State is { } liveProtection)
            {
                _selectedDesktopDeviceId ??= liveProtection.DeviceId != Guid.Empty ? liveProtection.DeviceId : null;
                UpdateDesktopPickerSelection(_selectedDesktopDeviceId);
                cache.SaveProtectionState(liveProtection);
                ApplyProtectionState(liveProtection, zone, now, isFromCache: false);
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
            }
            else if (protectionOutcome.Error is not null)
            {
                ErrorMessage = CloudErrors.Describe(protectionOutcome.Error);
                if (cache.TryGetProtectionState(requestedDeviceId, out var cachedProtection, out var protectionSavedAt)
                    && cachedProtection is not null)
                {
                    IsShowingCachedData = true;
                    CachedBannerText =
                        $"Đang xem dữ liệu lưu lúc {VietnameseFormat.DateTimeLocal(protectionSavedAt, zone)}.";
                    ApplyProtectionState(cachedProtection, zone, now, isFromCache: true);
                }
                else
                {
                    IsShowingCachedData = false;
                    CachedBannerText = string.Empty;
                    ApplyUnavailableProtectionCard();
                }
            }
            else
            {
                if (requestedDeviceId is { } missingId)
                    cache.RemoveProtectionState(missingId);

                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                ApplyUnavailableProtectionCard();
            }
        }
        catch (OperationCanceledException) when (effectiveToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            if (generation != _loadGeneration || (appState.IsLinked && appState.FamilyId != familyId))
                return;

            if (CloudErrors.IsUnauthorized(exception))
            {
                await session.HandleUnauthorizedAsync(exception);
                if (!appState.IsLinked)
                {
                    AvailableDesktops = [];
                    _selectedDesktopDeviceId = null;
                    CancelRateLimitCountdown();
                    ResetProtectionCard();
                }
                else
                {
                    return;
                }
            }

            ErrorMessage = CloudErrors.Describe(exception);

            if (appState.IsLinked
                && appState.FamilyId == familyId
                && cache.TryGetProtectionState(_selectedDesktopDeviceId, out var cachedProtection, out var protectionSavedAt)
                && cachedProtection is not null)
            {
                ApplyProtectionState(cachedProtection, zone, now, isFromCache: true);
                IsShowingCachedData = true;
                CachedBannerText =
                    $"Đang xem dữ liệu lưu lúc {VietnameseFormat.DateTimeLocal(protectionSavedAt, zone)}.";
            }
            else
            {
                if (appState.IsLinked)
                    ApplyUnavailableProtectionCard();

                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
            }
        }
        finally
        {
            if (ReferenceEquals(_activeLoadCts, loadCts))
                _activeLoadCts = null;

            if (generation == _loadGeneration)
            {
                IsLoading = false;
                IsRefreshing = false;
            }
        }
    }

    private async Task<bool> RefreshAvailableDesktopsBestEffortAsync(CancellationToken cancellationToken)
    {
        if (familyAdmin is null)
            return false;

        try
        {
            var devices = await familyAdmin.GetDevicesAsync(cancellationToken);
            var activeDesktops = ExtractActiveDesktops(devices);
            if (activeDesktops.Count == 0)
            {
                AvailableDesktops = [];
                _selectedDesktopDeviceId = null;
                appState.DesktopName = null;
                if (settings is not null)
                    settings.DesktopName = null;
                return true;
            }

            var selectedId = _selectedDesktopDeviceId is { } existing
                && activeDesktops.Any(d => d.Id == existing)
                    ? existing
                    : activeDesktops[0].Id;
            _selectedDesktopDeviceId = selectedId;
            AvailableDesktops = activeDesktops
                .Select(d => new DesktopTargetOption(d.Id, d.Name, d.Id == selectedId))
                .ToList();

            var chosen = activeDesktops.First(d => d.Id == selectedId);
            appState.DesktopName = chosen.Name;
            if (settings is not null)
                settings.DesktopName = chosen.Name;

            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            // Device list fetch is best-effort; offline fallback relies on cached protection state.
            return false;
        }
    }

    private static List<DeviceDto> ExtractActiveDesktops(IReadOnlyList<DeviceDto> devices) =>
        devices
            .Where(d => d.RevokedAtUtc is null
                && string.Equals(d.Kind, "Desktop", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(d => d.LastSeenAtUtc ?? d.CreatedAtUtc)
            .ToList();

    private void UpdateDesktopPickerSelection(Guid? selectedId)
    {
        if (AvailableDesktops.Count == 0)
            return;

        AvailableDesktops = AvailableDesktops
            .Select(d => d with { IsSelected = selectedId is { } id && d.Id == id })
            .ToList();

        if (AvailableDesktops.FirstOrDefault(d => d.IsSelected) is { } chosen)
        {
            DesktopDisplayName = chosen.Name;
            appState.DesktopName = chosen.Name;
            if (settings is not null)
                settings.DesktopName = chosen.Name;
        }
    }

    private async Task<(ProtectionStateDto? State, Exception? Error, Exception? UnauthorizedException)> TryLoadProtectionStateAsync(
        Guid? deviceId,
        CancellationToken cancellationToken)
    {
        try
        {
            var state = await data.GetProtectionStateAsync(deviceId, cancellationToken);
            return (state, null, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (CloudErrors.IsUnauthorized(ex))
        {
            return (null, null, ex);
        }
        catch (CloudApiException ex) when (ex.StatusCode == 404)
        {
            return (null, null, null);
        }
        catch (Exception ex)
        {
            return (null, ex, null);
        }
    }

    private async Task ExecuteProtectionCommandAsync(RemoteCommandKind kind)
    {
        if (!appState.IsLinked
            || IsCommandInFlight
            || _isAuthorizingCommand
            || RateLimitRemainingSeconds > 0
            || TargetDesktopDeviceId == Guid.Empty)
        {
            return;
        }

        // Pin target family and desktop device before opening confirmation/biometric dialogs
        // so background refreshes or re-pairing while the dialog is open cannot redirect the command (#167).
        var familyId = appState.FamilyId;
        var targetDeviceId = TargetDesktopDeviceId;
        var targetDesktopName = DesktopDisplayName;
        var previousCanRetry = CanRetryCommand;

        _isAuthorizingCommand = true;
        CanRetryCommand = false;
        NotifyProtectionComputedProperties();

        var authorized = false;
        try
        {
            if (kind == RemoteCommandKind.DisableProtection)
            {
                authorized = protectionAuth is not null
                    && await protectionAuth.AuthorizeDisableAsync(targetDesktopName);
            }
            else
            {
                authorized = protectionAuth is null
                    || await protectionAuth.ConfirmEnableAsync(targetDesktopName);
            }
        }
        finally
        {
            _isAuthorizingCommand = false;
            if (!authorized && !IsCommandInFlight)
            {
                CanRetryCommand = previousCanRetry;
            }

            NotifyProtectionComputedProperties();
        }

        if (!authorized
            || !appState.IsLinked
            || appState.FamilyId != familyId
            || TargetDesktopDeviceId != targetDeviceId
            || IsCommandInFlight)
        {
            return;
        }

        IsCommandInFlight = true;
        _lastFailedCommandKind = null;
        CanRetryCommand = false;
        CommandErrorMessage = string.Empty;
        CommandSuccessMessage = string.Empty;
        CommandStatusMessage = "Đang gửi lệnh…";

        try
        {
            var current = await data.CreateCommandAsync(new CreateCommandRequest(kind, targetDeviceId));
            if (!IsCurrentTargetDesktop(familyId, targetDeviceId))
                return;

            var attempt = 0;
            Exception? lastPollError = null;
            while (!IsTerminalCommandStatus(current.Status) && attempt < MaxCommandPollAttempts)
            {
                attempt++;
                CommandStatusMessage = current.Status == RemoteCommandStatus.Delivered
                    ? "Máy tính đã nhận lệnh, đang áp dụng…"
                    : "Đang gửi lệnh…";

                await _delay(CommandPollInterval, CancellationToken.None);
                if (!IsCurrentTargetDesktop(familyId, targetDeviceId))
                    return;

                try
                {
                    current = await data.GetCommandAsync(current.Id);
                    lastPollError = null;
                }
                catch (Exception pollEx) when (CloudErrors.IsUnauthorized(pollEx))
                {
                    throw;
                }
                catch (CloudApiException pollApiEx) when (pollApiEx.StatusCode == 404)
                {
                    throw;
                }
                catch (Exception pollEx)
                {
                    lastPollError = pollEx;
                }
            }

            if (!IsCurrentTargetDesktop(familyId, targetDeviceId))
                return;

            switch (current.Status)
            {
                case RemoteCommandStatus.Succeeded:
                    await RefreshProtectionStateAfterCommandAsync(familyId, targetDeviceId, kind);
                    var successText = kind == RemoteCommandKind.EnableProtection
                        ? "Đã bật bảo vệ từ xa."
                        : "Đã tắt bảo vệ từ xa.";
                    CommandSuccessMessage = successText;
                    if (protectionAuth is not null)
                        await protectionAuth.NotifySuccessAsync(successText);
                    break;

                case RemoteCommandStatus.Failed:
                    _lastFailedCommandKind = kind;
                    CanRetryCommand = true;
                    CommandErrorMessage = DescribeCommandFailure(current.ResultCode);
                    break;

                case RemoteCommandStatus.Expired:
                    _lastFailedCommandKind = kind;
                    CanRetryCommand = true;
                    CommandErrorMessage = IsDesktopOnline
                        ? "Lệnh đã hết hạn trước khi máy tính xác nhận."
                        : "Lệnh đã hết hạn vì máy tính đang ngoại tuyến.";
                    break;

                case RemoteCommandStatus.Cancelled:
                    _lastFailedCommandKind = kind;
                    CanRetryCommand = true;
                    CommandErrorMessage = "Lệnh đã bị hủy hoặc được thay thế bởi lệnh khác.";
                    break;

                default:
                    _lastFailedCommandKind = kind;
                    CanRetryCommand = true;
                    CommandErrorMessage = lastPollError is not null
                        ? CloudErrors.Describe(lastPollError)
                        : IsDesktopOnline
                            ? "Quá 30 giây chưa nhận được phản hồi từ máy tính. Vui lòng thử lại."
                            : "Máy tính đang ngoại tuyến nên chưa thực thi được lệnh. Hãy bật mạng máy tính rồi thử lại.";
                    break;
            }
        }
        catch (Exception ex)
        {
            if (CloudErrors.IsUnauthorized(ex))
            {
                await session.HandleUnauthorizedAsync(ex);
                if (!appState.IsLinked)
                {
                    CancelRateLimitCountdown();
                    ResetProtectionCard();
                    ErrorMessage = CloudErrors.SessionExpired;
                }

                return;
            }

            if (ex is CloudApiException { StatusCode: 409 } or CloudApiException { Code: "command_pending" })
            {
                _lastFailedCommandKind = kind;
                CanRetryCommand = true;
                CommandErrorMessage = "Đang có lệnh chờ trên máy tính.";
                return;
            }

            if (ex is CloudApiException { StatusCode: 429 } rateLimited)
            {
                _lastFailedCommandKind = kind;
                var retrySeconds = Math.Clamp(
                    (int)Math.Ceiling((rateLimited.RetryAfter ?? TimeSpan.FromSeconds(30)).TotalSeconds),
                    1,
                    3600);
                StartRateLimitCountdown(retrySeconds);
                return;
            }

            if (ex is CloudApiException { StatusCode: 404 })
            {
                _lastFailedCommandKind = null;
                CanRetryCommand = false;
                CommandErrorMessage = "Không tìm thấy máy tính đã ghép nối.";
                return;
            }

            _lastFailedCommandKind = kind;
            CanRetryCommand = true;
            CommandErrorMessage = CloudErrors.Describe(ex);
        }
        finally
        {
            CommandStatusMessage = string.Empty;
            IsCommandInFlight = false;
            NotifyProtectionComputedProperties();
        }
    }

    private async Task RefreshProtectionStateAfterCommandAsync(
        Guid? expectedFamilyId,
        Guid targetDeviceId,
        RemoteCommandKind appliedKind)
    {
        var zone = FamilyCalendar.Resolve(appState.TimeZone);
        var now = Now();

        try
        {
            var refreshed = await data.GetProtectionStateAsync(targetDeviceId);
            if (!IsCurrentTargetDesktop(expectedFamilyId, targetDeviceId))
                return;

            if (refreshed is not null)
            {
                var effective = !refreshed.HasState
                    || refreshed.Enabled != (appliedKind == RemoteCommandKind.EnableProtection)
                    ? refreshed with
                    {
                        HasState = true,
                        Enabled = appliedKind == RemoteCommandKind.EnableProtection,
                        Source = ProtectionStateSource.Remote,
                        LastChangedAtUtc = now,
                        UpdatedAtUtc = now,
                    }
                    : refreshed;

                cache.SaveProtectionState(effective);
                ApplyProtectionState(effective, zone, now, isFromCache: false);
                return;
            }
        }
        catch (Exception ex) when (CloudErrors.IsUnauthorized(ex))
        {
            throw;
        }
        catch
        {
        }

        if (!IsCurrentTargetDesktop(expectedFamilyId, targetDeviceId))
            return;

        var fallback = new ProtectionStateDto(
            targetDeviceId,
            DesktopDisplayName,
            HasState: true,
            Enabled: appliedKind == RemoteCommandKind.EnableProtection,
            Source: ProtectionStateSource.Remote,
            ScheduleOverrideUntilUtc: null,
            LastChangedAtUtc: now,
            UpdatedAtUtc: now,
            LastSeenAtUtc: now,
            ServerTimeUtc: now);
        cache.SaveProtectionState(fallback);
        ApplyProtectionState(fallback, zone, now, isFromCache: false);
    }

    private bool IsCurrentTargetDesktop(Guid? expectedFamilyId, Guid targetDeviceId) =>
        appState.IsLinked
        && appState.FamilyId == expectedFamilyId
        && TargetDesktopDeviceId == targetDeviceId
        && (AvailableDesktops.Count == 0 || AvailableDesktops.Any(d => d.Id == targetDeviceId));

    private void ApplyProtectionState(
        ProtectionStateDto state,
        TimeZoneInfo zone,
        DateTimeOffset localClockNow,
        bool isFromCache)
    {
        HasProtectionCard = true;
        TargetDesktopDeviceId = state.DeviceId;
        DesktopDisplayName = string.IsNullOrWhiteSpace(state.DeviceName)
            ? appState.DesktopName ?? "Máy tính học sinh"
            : state.DeviceName;

        var referenceNow = !isFromCache && state.ServerTimeUtc != default
            ? state.ServerTimeUtc
            : localClockNow;

        if (state.LastSeenAtUtc is { } lastSeen)
        {
            var age = referenceNow - lastSeen;
            if (age <= DesktopOnlineThreshold)
            {
                IsDesktopOnline = true;
                DesktopPresenceText = "Máy tính đang trực tuyến";
            }
            else
            {
                IsDesktopOnline = false;
                DesktopPresenceText =
                    $"Máy tính offline từ {VietnameseFormat.DateTimeLocal(lastSeen, zone)}";
            }
        }
        else
        {
            IsDesktopOnline = false;
            DesktopPresenceText = "Máy tính chưa kết nối";
        }

        if (!state.HasState || state.Enabled is null)
        {
            IsProtectionEnabled = null;
            ProtectionStatusText = "Chưa rõ";
            ProtectionSourceText = "Chưa nhận trạng thái từ máy tính";
        }
        else
        {
            IsProtectionEnabled = state.Enabled.Value;
            ProtectionStatusText = state.Enabled.Value ? "Đang bật" : "Đang tắt";

            var sourceLabel = state.Source switch
            {
                ProtectionStateSource.Manual => "Nguồn: Thủ công",
                ProtectionStateSource.Schedule => "Nguồn: Theo lịch",
                ProtectionStateSource.Remote => "Nguồn: Từ xa",
                _ => "Nguồn: Đã tắt",
            };

            if (state.ScheduleOverrideUntilUtc is { } overrideUntil && overrideUntil > referenceNow)
            {
                sourceLabel +=
                    $" (tạm dừng lịch đến {VietnameseFormat.TimeLocal(overrideUntil, zone)})";
            }

            ProtectionSourceText = sourceLabel;
        }

        var updatedTimestamp = state.LastChangedAtUtc ?? state.UpdatedAtUtc;
        ProtectionUpdatedText = updatedTimestamp is { } ts
            ? $"Cập nhật lúc {VietnameseFormat.DateTimeLocal(ts, zone)}"
            : "Chưa có thời gian cập nhật";

        NotifyProtectionComputedProperties();
    }

    private void ApplyUnavailableProtectionCard()
    {
        HasProtectionCard = appState.IsLinked;
        TargetDesktopDeviceId = Guid.Empty;
        DesktopDisplayName = string.IsNullOrWhiteSpace(appState.DesktopName)
            ? "Máy tính học sinh"
            : appState.DesktopName!;
        IsProtectionEnabled = null;
        ProtectionStatusText = "Chưa rõ";
        ProtectionSourceText = "Chưa nhận trạng thái từ máy tính";
        ProtectionUpdatedText = "Chưa có thời gian cập nhật";
        IsDesktopOnline = false;
        DesktopPresenceText = "Máy tính chưa kết nối";
        NotifyProtectionComputedProperties();
    }

    private void ResetProtectionCard()
    {
        HasProtectionCard = false;
        TargetDesktopDeviceId = Guid.Empty;
        DesktopDisplayName = "Máy tính học sinh";
        IsProtectionEnabled = null;
        ProtectionStatusText = "Chưa rõ";
        ProtectionSourceText = "Chưa nhận trạng thái từ máy tính";
        ProtectionUpdatedText = "Chưa có thời gian cập nhật";
        IsDesktopOnline = false;
        DesktopPresenceText = "Máy tính chưa kết nối";
        CommandStatusMessage = string.Empty;
        CommandSuccessMessage = string.Empty;
        CommandErrorMessage = string.Empty;
        CanRetryCommand = false;
        _lastFailedCommandKind = null;
        NotifyProtectionComputedProperties();
    }

    private void StartRateLimitCountdown(int seconds)
    {
        CancelRateLimitCountdown();
        var cts = new CancellationTokenSource();
        _rateLimitCts = cts;
        RateLimitRemainingSeconds = seconds;
        CanRetryCommand = false;
        CommandErrorMessage = $"Giới hạn gửi lệnh: vui lòng thử lại sau {seconds} giây.";

        _ = RunRateLimitCountdownAsync(seconds, cts);
    }

    private async Task RunRateLimitCountdownAsync(int initialSeconds, CancellationTokenSource cts)
    {
        try
        {
            var remaining = initialSeconds;
            while (remaining > 0 && !cts.IsCancellationRequested)
            {
                await _delay(TimeSpan.FromSeconds(1), cts.Token);
                if (cts.IsCancellationRequested)
                    return;

                remaining--;
                RateLimitRemainingSeconds = remaining;
                if (remaining > 0)
                {
                    CommandErrorMessage =
                        $"Giới hạn gửi lệnh: vui lòng thử lại sau {remaining} giây.";
                }
            }

            if (!cts.IsCancellationRequested)
            {
                CommandErrorMessage = string.Empty;
                CanRetryCommand = _lastFailedCommandKind is not null;
                NotifyProtectionComputedProperties();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void CancelRateLimitCountdown()
    {
        if (_rateLimitCts is { } cts)
        {
            _rateLimitCts = null;
            cts.Cancel();
            cts.Dispose();
        }

        RateLimitRemainingSeconds = 0;
    }

    private static bool IsTerminalCommandStatus(RemoteCommandStatus status) =>
        status is RemoteCommandStatus.Succeeded
            or RemoteCommandStatus.Failed
            or RemoteCommandStatus.Expired
            or RemoteCommandStatus.Cancelled;

    private static string DescribeCommandFailure(string? resultCode) => resultCode switch
    {
        "protection_engine_error" =>
            "Không thực thi được lệnh vì bộ máy bảo vệ trên máy tính đang gặp lỗi.",
        "service_unavailable" =>
            "Dịch vụ bảo vệ trên máy tính hiện không phản hồi. Vui lòng thử lại.",
        "settings_missing" =>
            "Máy tính chưa hoàn tất thiết lập ban đầu nên chưa thể bật/tắt bảo vệ.",
        "unauthorized" =>
            "Máy tính từ chối lệnh điều khiển từ xa.",
        _ => "Máy tính không thực thi được lệnh. Vui lòng thử lại.",
    };

    private void NotifyProtectionComputedProperties()
    {
        OnPropertyChanged(nameof(IsProtectionActive));
        OnPropertyChanged(nameof(IsProtectionOff));
        OnPropertyChanged(nameof(IsProtectionUnknown));
        OnPropertyChanged(nameof(IsToggleTargetDisable));
        OnPropertyChanged(nameof(CanSendProtectionCommand));
        OnPropertyChanged(nameof(CanOpenLiveSnapshot));
        OnPropertyChanged(nameof(ToggleButtonText));
        OnPropertyChanged(nameof(ProtectionAccessibilityDescription));
        OnPropertyChanged(nameof(ToggleButtonAccessibilityDescription));
        OnPropertyChanged(nameof(CanRetryCommand));
    }

    private bool IsDisplayedFamilyCurrent() =>
        appState.IsLinked
            ? _displayedFamilyId == appState.FamilyId
            : _displayedFamilyId is null;

    private static void CancelSafely(CancellationTokenSource? cts)
    {
        if (cts is null)
            return;

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private DateTimeOffset Now() => clock?.Invoke() ?? DateTimeOffset.UtcNow;
}
