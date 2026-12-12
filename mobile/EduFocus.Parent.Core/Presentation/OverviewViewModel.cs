using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Protection;
using EduFocus.Cloud.Contracts.Reports;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Parent.Core.Services;

namespace EduFocus.Parent.Core.Presentation;

public sealed partial class OverviewViewModel(
    IParentDataService data,
    ParentDataCache cache,
    AppState appState,
    SessionExpiryService session,
    Func<DateTimeOffset>? clock = null,
    IRemoteProtectionAuthService? protectionAuth = null,
    Func<TimeSpan, CancellationToken, Task>? delay = null) : ObservableObject
{
    public static readonly TimeSpan DesktopOnlineThreshold = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan CommandPollInterval = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan CommandPollTimeout = TimeSpan.FromSeconds(30);
    public const int MaxCommandPollAttempts = 15;

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private CancellationTokenSource? _rateLimitCts;
    private RemoteCommandKind? _lastFailedCommandKind;
    private Guid? _displayedFamilyId;
    private bool _isAuthorizingCommand;

    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isRefreshing;
    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private bool _isShowingCachedData;
    [ObservableProperty] private string _cachedBannerText = string.Empty;
    [ObservableProperty] private bool _hasSummary;
    [ObservableProperty] private bool _showEmptyState;
    [ObservableProperty] private string _greetingText = string.Empty;
    [ObservableProperty] private string _todayText = string.Empty;
    [ObservableProperty] private string _studyTimeText = "—";
    [ObservableProperty] private string _activeTimeText = "—";
    [ObservableProperty] private string _onlineClassTimeText = "—";
    [ObservableProperty] private string _sessionsText = "—";
    [ObservableProperty] private string _blockedText = "—";
    [ObservableProperty] private string _attentionText = "—";
    [ObservableProperty] private string _coverageText = "—";
    [ObservableProperty] private double _attentionPercentValue;
    [ObservableProperty] private double _coveragePercentValue;
    [ObservableProperty] private bool _showCoverageWarning;
    [ObservableProperty] private string _lastUpdatedText = string.Empty;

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
                ? $"Tắt bảo vệ từ xa trên {DesktopDisplayName}, yêu cầu xác thực sinh trắc học hoặc khóa thiết bị"
                : $"Bật bảo vệ từ xa trên {DesktopDisplayName}";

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
        if (IsLoading || IsRefreshing)
            return;

        await LoadCoreAsync(refresh: false);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        // RefreshView sets IsRefreshing before it invokes this command, so a
        // guard on IsRefreshing would swallow every pull-to-refresh and leave
        // the spinner stuck. Only an in-flight full load blocks a refresh.
        if (IsLoading)
        {
            IsRefreshing = false;
            return;
        }

        await LoadCoreAsync(refresh: true);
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
        if (refresh)
            IsRefreshing = true;
        else
            IsLoading = true;

        var zone = FamilyCalendar.Resolve(appState.TimeZone);
        var now = Now();
        var today = FamilyCalendar.Today(now, appState.TimeZone);
        GreetingText = Greeting(TimeZoneInfo.ConvertTime(now, zone));
        TodayText = $"Hôm nay, {VietnameseFormat.DateLong(today)}";
        ErrorMessage = string.Empty;

        try
        {
            if (!appState.IsLinked)
            {
                _displayedFamilyId = null;
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                CancelRateLimitCountdown();
                ResetProtectionCard();
                Apply(null, zone);
                return;
            }

            var familyId = appState.FamilyId;
            if (_displayedFamilyId != familyId)
            {
                _displayedFamilyId = familyId;
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                CancelRateLimitCountdown();
                ResetProtectionCard();
                Apply(null, zone);
            }

            var daysTask = data.GetDailyAsync(today, today);
            var protectionOutcome = await TryLoadProtectionStateAsync();
            var days = await daysTask;

            if (!appState.IsLinked || appState.FamilyId != familyId)
            {
                _displayedFamilyId = appState.IsLinked ? appState.FamilyId : null;
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                ResetProtectionCard();
                Apply(null, zone);
                return;
            }

            cache.MergeDaily(days);
            Apply(days.FirstOrDefault(d => d.LocalDate == today), zone);

            if (protectionOutcome.UnauthorizedException is { } authEx)
                throw authEx;

            if (protectionOutcome.State is { } liveProtection)
            {
                cache.SaveProtectionState(liveProtection);
                ApplyProtectionState(liveProtection, zone, now, isFromCache: false);
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
            }
            else if (protectionOutcome.Error is not null)
            {
                ErrorMessage = CloudErrors.Describe(protectionOutcome.Error);
                if (cache.TryGetProtectionState(out var cachedProtection, out var protectionSavedAt)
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
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                ApplyUnavailableProtectionCard();
            }
        }
        catch (Exception exception)
        {
            if (CloudErrors.IsUnauthorized(exception))
            {
                await session.HandleUnauthorizedAsync(exception);
                if (!appState.IsLinked)
                {
                    CancelRateLimitCountdown();
                    ResetProtectionCard();
                }
                else
                {
                    return;
                }
            }

            ErrorMessage = CloudErrors.Describe(exception);
            var usedCachedDaily = false;
            DateTimeOffset latestCachedAt = default;

            if (appState.IsLinked
                && cache.TryGetDaily(out var cached, out var savedAt)
                && cached.FirstOrDefault(d => d.LocalDate == today) is { } cachedToday)
            {
                usedCachedDaily = true;
                latestCachedAt = savedAt;
                Apply(cachedToday, zone);
            }
            else
            {
                Apply(null, zone);
            }

            var usedCachedProtection = false;
            if (appState.IsLinked
                && cache.TryGetProtectionState(out var cachedProtection, out var protectionSavedAt)
                && cachedProtection is not null)
            {
                usedCachedProtection = true;
                if (protectionSavedAt > latestCachedAt)
                    latestCachedAt = protectionSavedAt;
                ApplyProtectionState(cachedProtection, zone, now, isFromCache: true);
            }
            else if (appState.IsLinked)
            {
                ApplyUnavailableProtectionCard();
            }

            if (usedCachedDaily || usedCachedProtection)
            {
                IsShowingCachedData = true;
                CachedBannerText =
                    $"Đang xem dữ liệu lưu lúc {VietnameseFormat.DateTimeLocal(latestCachedAt, zone)}.";
            }
            else
            {
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
            }
        }
        finally
        {
            IsLoading = false;
            IsRefreshing = false;
        }
    }

    private async Task<(ProtectionStateDto? State, Exception? Error, Exception? UnauthorizedException)> TryLoadProtectionStateAsync()
    {
        try
        {
            var state = await data.GetProtectionStateAsync();
            return (state, null, null);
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
            if (!appState.IsLinked || appState.FamilyId != familyId)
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
                if (!appState.IsLinked || appState.FamilyId != familyId)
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

            if (!appState.IsLinked || appState.FamilyId != familyId)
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
            if (!appState.IsLinked || appState.FamilyId != expectedFamilyId)
                return;

            if (refreshed is not null)
            {
                // If the desktop reported command completion milliseconds before its
                // outbox protection_state batch landed on the relay, reflect the
                // confirmed command outcome immediately.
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

        // Fallback optimistic update when the command itself is already Succeeded.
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

    private void Apply(DailySummaryDto? summary, TimeZoneInfo zone)
    {
        HasSummary = summary is not null;
        ShowEmptyState = summary is null;

        if (summary is null)
        {
            StudyTimeText = "—";
            ActiveTimeText = "—";
            OnlineClassTimeText = "—";
            SessionsText = "—";
            BlockedText = "—";
            AttentionText = "—";
            CoverageText = "—";
            AttentionPercentValue = 0;
            CoveragePercentValue = 0;
            ShowCoverageWarning = false;
            LastUpdatedText = string.Empty;
            return;
        }

        StudyTimeText = VietnameseFormat.Duration(summary.StudySeconds);
        ActiveTimeText = VietnameseFormat.Duration(summary.ActiveSeconds);
        OnlineClassTimeText = VietnameseFormat.Duration(summary.OnlineClassSeconds);
        SessionsText = summary.SessionsCount.ToString(CultureInfo.InvariantCulture);
        BlockedText = summary.BlockedAttempts.ToString(CultureInfo.InvariantCulture);
        AttentionText = VietnameseFormat.Percent(summary.AttentionPercent);
        CoverageText = VietnameseFormat.Percent(summary.CoveragePercent);
        AttentionPercentValue = Fraction(summary.AttentionPercent);
        CoveragePercentValue = Fraction(summary.CoveragePercent);
        ShowCoverageWarning = summary.CoveragePercent is { } coverage && coverage < 50;
        LastUpdatedText =
            $"Cập nhật lúc {VietnameseFormat.DateTimeLocal(summary.GeneratedAtUtc, zone)}";
    }

    private DateTimeOffset Now() => clock?.Invoke() ?? DateTimeOffset.UtcNow;

    private static double Fraction(double? percent) =>
        percent is { } value ? Math.Clamp(value / 100d, 0d, 1d) : 0d;

    private static string Greeting(DateTimeOffset localNow) => localNow.Hour switch
    {
        < 11 => "Chào buổi sáng",
        < 14 => "Chào buổi trưa",
        < 18 => "Chào buổi chiều",
        _ => "Chào buổi tối",
    };
}
