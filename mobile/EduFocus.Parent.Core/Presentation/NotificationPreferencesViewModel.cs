using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Cloud.Contracts.Preferences;
using EduFocus.Parent.Core.Settings;

namespace EduFocus.Parent.Core.Presentation;

public sealed partial class NotificationPreferencesViewModel(
    IParentDataService data,
    AppState appState,
    SessionExpiryService session,
    ParentSettingsStore? settings = null) : ObservableObject
{
    public const string EqualQuietHoursMessage =
        "Giờ bắt đầu và kết thúc giờ yên tĩnh không được trùng nhau.";

    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isRefreshing;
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

    public bool HasPreferencesStatus => PreferencesStatus.Length > 0;

    public string QuietHoursDurationText =>
        QuietHoursOnboardingViewModel.FormatDurationText(ToMinutes(QuietStart), ToMinutes(QuietEnd));

    private string _timeZoneId = TimeZoneInfo.Local.Id;
    private bool _securityAlertBypassQuietHours = true;
    private int _loadGeneration;
    private Guid? _displayedFamilyId;
    private CancellationTokenSource? _activeLoadCts;
    private bool _applyingPreferences;
    private bool _preferencesDirty;

    partial void OnPreferencesStatusChanged(string value) =>
        OnPropertyChanged(nameof(HasPreferencesStatus));

    partial void OnAttentionAlertChanged(bool value) => MarkPreferencesDirty();
    partial void OnDailySummaryChanged(bool value) => MarkPreferencesDirty();
    partial void OnProtectionOffChanged(bool value) => MarkPreferencesDirty();
    partial void OnSecurityAlertChanged(bool value) => MarkPreferencesDirty();
    partial void OnBlockedAttemptChanged(bool value) => MarkPreferencesDirty();
    partial void OnActivityAlertChanged(bool value) => MarkPreferencesDirty();
    partial void OnSessionActivityReportChanged(bool value) => MarkPreferencesDirty();

    partial void OnQuietStartChanged(TimeSpan value)
    {
        MarkPreferencesDirty();
        OnPropertyChanged(nameof(QuietHoursDurationText));
    }

    partial void OnQuietEndChanged(TimeSpan value)
    {
        MarkPreferencesDirty();
        OnPropertyChanged(nameof(QuietHoursDurationText));
    }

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

        if (CanEditPreferences && _preferencesDirty && IsDisplayedFamilyCurrent())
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
    private async Task SavePreferencesAsync()
    {
        if (IsSavingPreferences || !CanEditPreferences)
            return;

        if (ToMinutes(QuietStart) == ToMinutes(QuietEnd))
        {
            PreferencesStatus = EqualQuietHoursMessage;
            PreferencesStatusIsError = true;
            return;
        }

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

        var familyId = appState.FamilyId;

        try
        {
            if (!appState.IsLinked)
            {
                _displayedFamilyId = null;
                _preferencesDirty = false;
                CanEditPreferences = false;
                PreferencesStatus = string.Empty;
                PreferencesStatusIsError = false;
                return;
            }

            if (_displayedFamilyId != familyId)
            {
                _displayedFamilyId = familyId;
                _preferencesDirty = false;
                CanEditPreferences = false;
                PreferencesStatus = string.Empty;
                PreferencesStatusIsError = false;
            }

            var preferences = await data.GetPreferencesAsync(effectiveToken);
            if (generation != _loadGeneration || !appState.IsLinked || appState.FamilyId != familyId)
                return;

            ApplyPreferences(preferences);
            CanEditPreferences = true;
            PreferencesStatus = string.Empty;
            PreferencesStatusIsError = false;
        }
        catch (OperationCanceledException) when (effectiveToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            if (generation != _loadGeneration || (appState.IsLinked && appState.FamilyId != familyId))
                return;

            if (CloudErrors.IsUnauthorized(exception))
                await session.HandleUnauthorizedAsync(exception, CancellationToken.None);

            CanEditPreferences = false;
            PreferencesStatus = CloudErrors.IsUnauthorized(exception)
                ? CloudErrors.SessionExpired
                : "Không tải được tùy chọn thông báo. Kéo xuống để thử lại.";
            PreferencesStatusIsError = true;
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

    private void ApplyPreferences(NotificationPreferencesDto preferences)
    {
        _applyingPreferences = true;
        try
        {
            _timeZoneId = !string.IsNullOrWhiteSpace(preferences.TimeZoneId)
                ? preferences.TimeZoneId.Trim()
                : FamilyCalendar.NormalizeIanaOrFallback(
                    appState.TimeZone,
                    TimeZoneInfo.Local.GetUtcOffset(DateTimeOffset.UtcNow),
                    TimeZoneInfo.Local.Id);

            appState.TimeZone = _timeZoneId;
            if (settings is not null)
            {
                settings.TimeZoneId = _timeZoneId;
            }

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
