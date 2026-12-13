using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Cloud.Contracts.Preferences;
using EduFocus.Parent.Core.Settings;

namespace EduFocus.Parent.Core.Presentation;

public sealed partial class QuietHoursOnboardingViewModel : ObservableObject
{
    public static readonly TimeSpan DefaultQuietStart = TimeSpan.FromHours(22);
    public static readonly TimeSpan DefaultQuietEnd = TimeSpan.FromHours(6);
    public static readonly TimeSpan EarlyQuietStart = TimeSpan.FromHours(21);
    public static readonly TimeSpan LateQuietEnd = TimeSpan.FromHours(7);
    public const int DefaultDailySummaryMinutes = 20 * 60 + 30;
    public const string EqualStartEndValidationMessage =
        "Giờ bắt đầu và kết thúc không được trùng nhau.";
    public const string SaveFailureInlineMessage =
        "Không lưu được giờ yên tĩnh. Bạn có thể chỉnh sau trong Cài đặt > Tùy chọn thông báo.";

    private readonly IParentDataService _data;
    private readonly ParentSettingsStore _settings;
    private readonly AppState _appState;
    private readonly SessionExpiryService _session;
    private readonly TimeZoneInfo _localTimeZone;
    private readonly Func<DateTimeOffset> _clock;

    private bool _attentionAlert = true;
    private bool _dailySummary = true;
    private bool _protectionOff = true;
    private bool _securityAlert = true;
    private int _dailySummaryMinutes = DefaultDailySummaryMinutes;
    private bool _securityAlertBypassQuietHours = true;
    private bool _blockedAttempt = true;
    private bool _activityAlert = true;
    private bool _sessionActivityReport = true;
    private bool _forceCustomPreset;

    public QuietHoursOnboardingViewModel(
        IParentDataService data,
        ParentSettingsStore settings,
        AppState appState,
        SessionExpiryService session,
        TimeZoneInfo? localTimeZone = null,
        Func<DateTimeOffset>? clock = null)
    {
        _data = data;
        _settings = settings;
        _appState = appState;
        _session = session;
        _localTimeZone = localTimeZone ?? TimeZoneInfo.Local;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    [ObservableProperty] private TimeSpan _quietStart = DefaultQuietStart;
    [ObservableProperty] private TimeSpan _quietEnd = DefaultQuietEnd;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isSaving;
    [ObservableProperty] private string _validationMessage = string.Empty;
    [ObservableProperty] private string _saveErrorMessage = string.Empty;
    [ObservableProperty] private bool _hasSaveFailed;

    private string? _serverTimeZoneId;

    public event EventHandler? Completed;

    public string TimeZoneId =>
        FamilyCalendar.TryNormalizeIanaForClaim(_localTimeZone.Id)
        ?? FamilyCalendar.TryNormalizeIanaForClaim(_serverTimeZoneId)
        ?? FamilyCalendar.TryNormalizeIanaForClaim(_appState.TimeZone)
        ?? FamilyCalendar.NormalizeIanaOrFallback(
            _localTimeZone.Id,
            _localTimeZone.GetUtcOffset(_clock()));

    public string TimeZoneNoteText =>
        $"Theo múi giờ điện thoại ({FormatGmtOffset(_localTimeZone.GetUtcOffset(_clock()))})";

    public bool IsTimeRangeValid => ToMinutes(QuietStart) != ToMinutes(QuietEnd);

    public bool IsOvernight => ToMinutes(QuietStart) > ToMinutes(QuietEnd);

    public int DurationMinutes => ComputeDurationMinutes(ToMinutes(QuietStart), ToMinutes(QuietEnd));

    public string DurationText => FormatDurationText(ToMinutes(QuietStart), ToMinutes(QuietEnd));

    public bool HasValidationError => ValidationMessage.Length > 0;

    public bool HasSaveError => SaveErrorMessage.Length > 0;

    public bool CanInteract => !IsSaving;

    public bool IsPreset22To06Selected =>
        !_forceCustomPreset
        && ToMinutes(QuietStart) == ToMinutes(DefaultQuietStart)
        && ToMinutes(QuietEnd) == ToMinutes(DefaultQuietEnd);

    public bool IsPreset21To07Selected =>
        !_forceCustomPreset
        && ToMinutes(QuietStart) == ToMinutes(EarlyQuietStart)
        && ToMinutes(QuietEnd) == ToMinutes(LateQuietEnd);

    public bool IsCustomPresetSelected =>
        _forceCustomPreset || (!IsPreset22To06Selected && !IsPreset21To07Selected);

    partial void OnQuietStartChanged(TimeSpan value) => OnQuietRangeChanged();

    partial void OnQuietEndChanged(TimeSpan value) => OnQuietRangeChanged();

    partial void OnIsSavingChanged(bool value) => OnPropertyChanged(nameof(CanInteract));

    partial void OnValidationMessageChanged(string value) =>
        OnPropertyChanged(nameof(HasValidationError));

    partial void OnSaveErrorMessageChanged(string value) =>
        OnPropertyChanged(nameof(HasSaveError));

    private void OnQuietRangeChanged()
    {
        ValidationMessage = IsTimeRangeValid
            ? string.Empty
            : EqualStartEndValidationMessage;

        OnPropertyChanged(nameof(IsTimeRangeValid));
        OnPropertyChanged(nameof(IsOvernight));
        OnPropertyChanged(nameof(DurationMinutes));
        OnPropertyChanged(nameof(DurationText));
        NotifyPresetProperties();
    }

    private void NotifyPresetProperties()
    {
        OnPropertyChanged(nameof(IsPreset22To06Selected));
        OnPropertyChanged(nameof(IsPreset21To07Selected));
        OnPropertyChanged(nameof(IsCustomPresetSelected));
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (IsLoading || IsSaving)
            return;

        IsLoading = true;
        _forceCustomPreset = false;
        ValidationMessage = string.Empty;
        SaveErrorMessage = string.Empty;
        HasSaveFailed = false;
        ResetPreferenceFieldsToDefault();
        QuietStart = DefaultQuietStart;
        QuietEnd = DefaultQuietEnd;
        OnPropertyChanged(nameof(TimeZoneNoteText));

        try
        {
            if (!_appState.IsLinked)
                return;

            var preferences = await _data.GetPreferencesAsync(cancellationToken);
            if (!_appState.IsLinked)
                return;

            ApplyFetchedPreferences(preferences);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (CloudErrors.IsUnauthorized(ex))
            {
                await _session.HandleUnauthorizedAsync(ex, CancellationToken.None);
            }

            // Network/server error during prefill is non-fatal: keep safe 22:00–06:00 defaults.
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void SelectPreset22To06()
    {
        _forceCustomPreset = false;
        QuietStart = DefaultQuietStart;
        QuietEnd = DefaultQuietEnd;
        NotifyPresetProperties();
    }

    [RelayCommand]
    private void SelectPreset21To07()
    {
        _forceCustomPreset = false;
        QuietStart = EarlyQuietStart;
        QuietEnd = LateQuietEnd;
        NotifyPresetProperties();
    }

    [RelayCommand]
    private void SelectCustomPreset()
    {
        _forceCustomPreset = true;
        NotifyPresetProperties();
    }

    [RelayCommand]
    private async Task SaveAndContinueAsync(CancellationToken cancellationToken = default)
    {
        if (IsSaving)
            return;

        if (!IsTimeRangeValid)
        {
            ValidationMessage = EqualStartEndValidationMessage;
            return;
        }

        ValidationMessage = string.Empty;
        SaveErrorMessage = string.Empty;
        HasSaveFailed = false;

        if (!_appState.IsLinked)
            return;

        var familyId = _appState.FamilyId;
        IsSaving = true;
        try
        {
            var updated = await _data.UpdatePreferencesAsync(
                new UpdateNotificationPreferencesRequest(
                    _attentionAlert,
                    _dailySummary,
                    _protectionOff,
                    _securityAlert,
                    ToMinutes(QuietStart),
                    ToMinutes(QuietEnd),
                    _dailySummaryMinutes,
                    TimeZoneId,
                    _securityAlertBypassQuietHours,
                    _blockedAttempt,
                    _activityAlert,
                    _sessionActivityReport),
                cancellationToken);

            if (!_appState.IsLinked || _appState.FamilyId != familyId)
                return;

            ApplyFetchedPreferences(updated);
            if (!string.IsNullOrWhiteSpace(updated.TimeZoneId))
            {
                var syncedTz = updated.TimeZoneId.Trim();
                _appState.TimeZone = syncedTz;
                _settings.TimeZoneId = syncedTz;
            }

            _settings.QuietHoursOnboardingDone = true;
            Completed?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (CloudErrors.IsUnauthorized(ex))
            {
                await _session.HandleUnauthorizedAsync(ex, CancellationToken.None);
                if (!_appState.IsLinked)
                    return;
            }

            HasSaveFailed = true;
            SaveErrorMessage = SaveFailureInlineMessage;
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void Skip()
    {
        if (IsSaving)
            return;

        _settings.QuietHoursOnboardingDone = true;
        Completed?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void ContinueAnyway()
    {
        if (IsSaving)
            return;

        _settings.QuietHoursOnboardingDone = true;
        Completed?.Invoke(this, EventArgs.Empty);
    }

    private void ResetPreferenceFieldsToDefault()
    {
        _attentionAlert = true;
        _dailySummary = true;
        _protectionOff = true;
        _securityAlert = true;
        _dailySummaryMinutes = DefaultDailySummaryMinutes;
        _securityAlertBypassQuietHours = true;
        _blockedAttempt = true;
        _activityAlert = true;
        _sessionActivityReport = true;
        _serverTimeZoneId = null;
    }

    private void ApplyFetchedPreferences(NotificationPreferencesDto preferences)
    {
        if (!string.IsNullOrWhiteSpace(preferences.TimeZoneId))
        {
            _serverTimeZoneId = preferences.TimeZoneId.Trim();
            if (string.IsNullOrWhiteSpace(_appState.TimeZone)
                || FamilyCalendar.IsSyntheticOffsetTimeZoneId(_appState.TimeZone))
            {
                _appState.TimeZone = _serverTimeZoneId;
                _settings.TimeZoneId = _serverTimeZoneId;
            }

            OnPropertyChanged(nameof(TimeZoneId));
            OnPropertyChanged(nameof(TimeZoneNoteText));
        }

        _attentionAlert = preferences.AttentionAlert;
        _dailySummary = preferences.DailySummary;
        _protectionOff = preferences.ProtectionOff;
        _securityAlert = preferences.SecurityAlert;
        _dailySummaryMinutes = Math.Clamp(preferences.DailySummaryMinutes, 0, 1439);
        _securityAlertBypassQuietHours = preferences.SecurityAlertBypassQuietHours;
        _blockedAttempt = preferences.BlockedAttempt;
        _activityAlert = preferences.ActivityAlert;
        _sessionActivityReport = preferences.SessionActivityReport;

        var start = TimeOf(preferences.QuietStartMinutes);
        var end = TimeOf(preferences.QuietEndMinutes);
        QuietStart = start;
        QuietEnd = end;
        NotifyPresetProperties();
    }

    public static int ComputeDurationMinutes(int startMinutes, int endMinutes)
    {
        if (startMinutes == endMinutes)
            return 0;

        return endMinutes > startMinutes
            ? endMinutes - startMinutes
            : (1440 - startMinutes) + endMinutes;
    }

    public static string FormatDurationText(int startMinutes, int endMinutes)
    {
        var total = ComputeDurationMinutes(startMinutes, endMinutes);
        if (total == 0)
            return "0 phút";

        var hours = total / 60;
        var mins = total % 60;
        var spanText = (hours, mins) switch
        {
            (> 0, 0) => $"{hours.ToString(CultureInfo.InvariantCulture)} giờ",
            (0, > 0) => $"{mins.ToString(CultureInfo.InvariantCulture)} phút",
            _ => $"{hours.ToString(CultureInfo.InvariantCulture)} giờ {mins.ToString(CultureInfo.InvariantCulture)} phút",
        };

        return startMinutes > endMinutes
            ? $"Thời lượng: {spanText} (qua đêm)"
            : $"Thời lượng: {spanText}";
    }

    public static string FormatGmtOffset(TimeSpan offset)
    {
        var sign = offset < TimeSpan.Zero ? "-" : "+";
        var abs = offset.Duration();
        return abs.Minutes == 0
            ? $"GMT{sign}{abs.Hours.ToString(CultureInfo.InvariantCulture)}"
            : $"GMT{sign}{abs.Hours.ToString(CultureInfo.InvariantCulture)}:{abs.Minutes.ToString("00", CultureInfo.InvariantCulture)}";
    }

    private static TimeSpan TimeOf(int minutes) =>
        TimeSpan.FromMinutes(Math.Clamp(minutes, 0, 1439));

    private static int ToMinutes(TimeSpan time) =>
        Math.Clamp((int)time.TotalMinutes, 0, 1439);
}
