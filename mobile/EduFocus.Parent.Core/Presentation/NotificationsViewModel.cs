using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Cloud.Contracts.Notifications;
using EduFocus.Cloud.Contracts.Preferences;

namespace EduFocus.Parent.Core.Presentation;

public sealed partial class NotificationsViewModel(
    IParentDataService data,
    ParentDataCache cache,
    AppState appState,
    SessionExpiryService session) : ObservableObject
{
    public const int PageSize = 50;

    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isRefreshing;
    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private bool _isShowingCachedData;
    [ObservableProperty] private string _cachedBannerText = string.Empty;
    [ObservableProperty] private IReadOnlyList<NotificationItem> _items = [];
    [ObservableProperty] private bool _hasItems;
    [ObservableProperty] private bool _showEmptyState;
    [ObservableProperty] private bool _canLoadMore;
    [ObservableProperty] private bool _isLoadingMore;
    [ObservableProperty] private bool _canEditPreferences;
    [ObservableProperty] private bool _attentionAlert;
    [ObservableProperty] private bool _dailySummary;
    [ObservableProperty] private bool _protectionOff;
    [ObservableProperty] private bool _securityAlert;
    [ObservableProperty] private bool _blockedAttempt;
    [ObservableProperty] private bool _activityAlert;
    [ObservableProperty] private bool _sessionActivityReport;
    [ObservableProperty] private TimeSpan _quietStart = TimeSpan.FromHours(22);
    [ObservableProperty] private TimeSpan _quietEnd = TimeSpan.FromHours(6);
    [ObservableProperty] private TimeSpan _dailySummaryTime = new(20, 30, 0);
    [ObservableProperty] private bool _isSavingPreferences;
    [ObservableProperty] private string _preferencesStatus = string.Empty;
    [ObservableProperty] private bool _preferencesStatusIsError;

    public bool HasError => ErrorMessage.Length > 0;

    public bool HasPreferencesStatus => PreferencesStatus.Length > 0;

    private string? _nextBefore;
    private string _timeZoneId = TimeZoneInfo.Local.Id;
    private bool _securityAlertBypassQuietHours = true;
    private int _loadGeneration;
    private Guid? _displayedFamilyId;
    private CancellationTokenSource? _activeLoadCts;
    private CancellationTokenSource? _activeLoadMoreCts;
    private bool _applyingPreferences;
    private bool _preferencesDirty;
    private List<NotificationItem> _loaded = [];

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    partial void OnPreferencesStatusChanged(string value) =>
        OnPropertyChanged(nameof(HasPreferencesStatus));

    partial void OnAttentionAlertChanged(bool value) => MarkPreferencesDirty();
    partial void OnDailySummaryChanged(bool value) => MarkPreferencesDirty();
    partial void OnProtectionOffChanged(bool value) => MarkPreferencesDirty();
    partial void OnSecurityAlertChanged(bool value) => MarkPreferencesDirty();
    partial void OnBlockedAttemptChanged(bool value) => MarkPreferencesDirty();
    partial void OnActivityAlertChanged(bool value) => MarkPreferencesDirty();
    partial void OnSessionActivityReportChanged(bool value) => MarkPreferencesDirty();
    partial void OnQuietStartChanged(TimeSpan value) => MarkPreferencesDirty();
    partial void OnQuietEndChanged(TimeSpan value) => MarkPreferencesDirty();
    partial void OnDailySummaryTimeChanged(TimeSpan value) => MarkPreferencesDirty();

    private void MarkPreferencesDirty()
    {
        if (!_applyingPreferences && CanEditPreferences)
        {
            _preferencesDirty = true;
        }
    }

    public async Task LoadAsync()
    {
        if ((IsLoading || IsRefreshing) && IsDisplayedFamilyCurrent())
            return;

        await LoadCoreAsync(refresh: false);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        // RefreshView sets IsRefreshing before it invokes this command, so a
        // guard on IsRefreshing would swallow every pull-to-refresh and leave
        // the spinner stuck. Only an in-flight full load for the same family blocks a refresh.
        if (IsLoading && IsDisplayedFamilyCurrent())
        {
            IsRefreshing = false;
            return;
        }

        await LoadCoreAsync(refresh: true);
    }

    [RelayCommand]
    private async Task LoadMoreAsync()
    {
        if (IsLoadingMore
            || IsLoading
            || IsRefreshing
            || _nextBefore is null
            || !appState.IsLinked
            || appState.FamilyId is not { } familyId
            || _displayedFamilyId != familyId)
        {
            return;
        }

        var generation = _loadGeneration;
        var cursor = _nextBefore;
        CancelSafely(_activeLoadMoreCts);
        using var loadMoreCts = new CancellationTokenSource();
        _activeLoadMoreCts = loadMoreCts;

        IsLoadingMore = true;
        ErrorMessage = string.Empty;
        try
        {
            var page = await data.GetNotificationsAsync(PageSize, cursor, loadMoreCts.Token);
            if (generation != _loadGeneration || !appState.IsLinked || appState.FamilyId != familyId)
                return;

            _nextBefore = page.NextBefore;
            ApplyPage(page.Items, replace: false);
        }
        catch (OperationCanceledException) when (loadMoreCts.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            if (generation != _loadGeneration || !appState.IsLinked || appState.FamilyId != familyId)
                return;

            if (CloudErrors.IsUnauthorized(exception))
                await session.HandleUnauthorizedAsync(exception, CancellationToken.None);

            ErrorMessage = CloudErrors.Describe(exception);
        }
        finally
        {
            if (ReferenceEquals(_activeLoadMoreCts, loadMoreCts))
                _activeLoadMoreCts = null;

            if (generation == _loadGeneration && appState.IsLinked && appState.FamilyId == familyId)
            {
                IsLoadingMore = false;
                CanLoadMore = _nextBefore is not null;
            }
            else if (generation == _loadGeneration)
            {
                IsLoadingMore = false;
                CanLoadMore = false;
            }
        }
    }

    [RelayCommand]
    private async Task SavePreferencesAsync()
    {
        if (IsSavingPreferences || !CanEditPreferences)
            return;

        IsSavingPreferences = true;
        PreferencesStatus = string.Empty;
        PreferencesStatusIsError = false;
        try
        {
            var updated = await data.UpdatePreferencesAsync(new UpdateNotificationPreferencesRequest(
                AttentionAlert,
                DailySummary,
                ProtectionOff,
                SecurityAlert,
                ToMinutes(QuietStart),
                ToMinutes(QuietEnd),
                ToMinutes(DailySummaryTime),
                _timeZoneId,
                _securityAlertBypassQuietHours,
                BlockedAttempt,
                ActivityAlert,
                SessionActivityReport));

            ApplyPreferences(updated);
            PreferencesStatus = "Đã lưu tùy chọn thông báo.";
        }
        catch (Exception exception)
        {
            if (CloudErrors.IsUnauthorized(exception))
                await session.HandleUnauthorizedAsync(exception, CancellationToken.None);

            PreferencesStatus = CloudErrors.IsUnauthorized(exception)
                ? CloudErrors.SessionExpired
                : "Không lưu được tùy chọn. Kiểm tra kết nối và thử lại.";
            PreferencesStatusIsError = true;
        }
        finally
        {
            IsSavingPreferences = false;
        }
    }

    private async Task LoadCoreAsync(bool refresh)
    {
        var generation = ++_loadGeneration;
        CancelSafely(_activeLoadMoreCts);
        CancelSafely(_activeLoadCts);
        using var loadCts = new CancellationTokenSource();
        _activeLoadCts = loadCts;
        var effectiveToken = loadCts.Token;

        IsLoadingMore = false;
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
        var familyId = appState.FamilyId;
        ErrorMessage = string.Empty;

        try
        {
            try
            {
                if (!appState.IsLinked)
                {
                    _displayedFamilyId = null;
                    _preferencesDirty = false;
                    _nextBefore = null;
                    IsShowingCachedData = false;
                    CachedBannerText = string.Empty;
                    CanEditPreferences = false;
                    PreferencesStatus = string.Empty;
                    PreferencesStatusIsError = false;
                    ApplyPage([], replace: true);
                    return;
                }

                if (_displayedFamilyId != familyId)
                {
                    _displayedFamilyId = familyId;
                    _preferencesDirty = false;
                    _nextBefore = null;
                    IsShowingCachedData = false;
                    CachedBannerText = string.Empty;
                    CanEditPreferences = false;
                    PreferencesStatus = string.Empty;
                    PreferencesStatusIsError = false;
                    ApplyPage([], replace: true);
                }

                var page = await data.GetNotificationsAsync(PageSize, before: null, effectiveToken);
                if (generation != _loadGeneration)
                    return;

                if (!appState.IsLinked || appState.FamilyId != familyId)
                {
                    _displayedFamilyId = null;
                    _preferencesDirty = false;
                    _nextBefore = null;
                    IsShowingCachedData = false;
                    CachedBannerText = string.Empty;
                    CanEditPreferences = false;
                    PreferencesStatus = string.Empty;
                    PreferencesStatusIsError = false;
                    ApplyPage([], replace: true);
                    return;
                }

                cache.SaveNotifications(page);
                _nextBefore = page.NextBefore;
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                ApplyPage(page.Items, replace: true);
            }
            catch (OperationCanceledException) when (effectiveToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                if (generation != _loadGeneration)
                    return;

                if (CloudErrors.IsUnauthorized(exception))
                    await session.HandleUnauthorizedAsync(exception);

                if (appState.IsLinked && appState.FamilyId != familyId)
                    return;

                ErrorMessage = CloudErrors.Describe(exception);
                if (appState.IsLinked && cache.TryGetNotifications(out var cachedPage, out var savedAt))
                {
                    IsShowingCachedData = true;
                    CachedBannerText =
                        $"Đang xem dữ liệu lưu lúc {VietnameseFormat.DateTimeLocal(savedAt, zone)}.";
                    _nextBefore = cachedPage.NextBefore;
                    ApplyPage(cachedPage.Items, replace: true);
                }
                else
                {
                    IsShowingCachedData = false;
                    CachedBannerText = string.Empty;
                    _nextBefore = null;
                    ApplyPage([], replace: true);
                }
            }

            if (generation == _loadGeneration
                && appState.IsLinked
                && appState.FamilyId == familyId
                && !IsSavingPreferences
                && (!CanEditPreferences || !_preferencesDirty || refresh))
            {
                await LoadPreferencesAsync(generation, familyId, effectiveToken);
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

    private async Task LoadPreferencesAsync(
        int generation,
        Guid? expectedFamilyId,
        CancellationToken cancellationToken)
    {
        try
        {
            var preferences = await data.GetPreferencesAsync(cancellationToken);
            if (generation != _loadGeneration || !appState.IsLinked || appState.FamilyId != expectedFamilyId)
                return;

            ApplyPreferences(preferences);
            CanEditPreferences = true;
            PreferencesStatus = string.Empty;
            PreferencesStatusIsError = false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            if (generation != _loadGeneration || (appState.IsLinked && appState.FamilyId != expectedFamilyId))
                return;

            if (CloudErrors.IsUnauthorized(exception))
                await session.HandleUnauthorizedAsync(exception, CancellationToken.None);

            CanEditPreferences = false;
            PreferencesStatus = CloudErrors.IsUnauthorized(exception)
                ? CloudErrors.SessionExpired
                : "Không tải được tùy chọn thông báo. Kéo xuống để thử lại.";
            PreferencesStatusIsError = true;
        }
    }

    private void ApplyPreferences(NotificationPreferencesDto preferences)
    {
        _applyingPreferences = true;
        try
        {
            _timeZoneId = string.IsNullOrWhiteSpace(preferences.TimeZoneId)
                ? appState.TimeZone ?? TimeZoneInfo.Local.Id
                : preferences.TimeZoneId;

            AttentionAlert = preferences.AttentionAlert;
            DailySummary = preferences.DailySummary;
            ProtectionOff = preferences.ProtectionOff;
            SecurityAlert = preferences.SecurityAlert;
            BlockedAttempt = preferences.BlockedAttempt;
            ActivityAlert = preferences.ActivityAlert;
            SessionActivityReport = preferences.SessionActivityReport;
            QuietStart = TimeOf(preferences.QuietStartMinutes);
            QuietEnd = TimeOf(preferences.QuietEndMinutes);
            DailySummaryTime = TimeOf(preferences.DailySummaryMinutes);
            _securityAlertBypassQuietHours = preferences.SecurityAlertBypassQuietHours;
            _preferencesDirty = false;
        }
        finally
        {
            _applyingPreferences = false;
        }
    }

    private void ApplyPage(IReadOnlyList<NotificationDto> notifications, bool replace)
    {
        var zone = FamilyCalendar.Resolve(appState.TimeZone);
        var mapped = notifications.Select(n => new NotificationItem(n, zone)).ToList();
        _loaded = replace ? mapped : [.. _loaded, .. mapped];
        Items = _loaded;
        HasItems = _loaded.Count > 0;
        ShowEmptyState = !HasItems;
        CanLoadMore = _nextBefore is not null;
    }

    private static TimeSpan TimeOf(int minutes) =>
        TimeSpan.FromMinutes(Math.Clamp(minutes, 0, 1439));

    private static int ToMinutes(TimeSpan time) =>
        Math.Clamp((int)time.TotalMinutes, 0, 1439);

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
}
