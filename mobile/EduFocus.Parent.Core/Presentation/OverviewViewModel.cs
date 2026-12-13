using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Cloud.Contracts.Reports;

namespace EduFocus.Parent.Core.Presentation;

public sealed partial class OverviewViewModel : ObservableObject
{
    private readonly IParentDataService _data;
    private readonly ParentDataCache _cache;
    private readonly AppState _appState;
    private readonly SessionExpiryService _session;
    private readonly Func<DateTimeOffset>? _clock;
    private readonly NotificationBadgeService? _badgeService;
    private Guid? _displayedFamilyId;
    private long _loadGeneration;
    private CancellationTokenSource? _activeLoadCts;

    public OverviewViewModel(
        IParentDataService data,
        ParentDataCache cache,
        AppState appState,
        SessionExpiryService session,
        Func<DateTimeOffset>? clock = null,
        NotificationBadgeService? badgeService = null)
    {
        _data = data;
        _cache = cache;
        _appState = appState;
        _session = session;
        _clock = clock;
        _badgeService = badgeService;

        if (_badgeService is not null)
        {
            _badgeService.PropertyChanged += OnBadgeServicePropertyChanged;
        }
    }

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

    public bool HasError => ErrorMessage.Length > 0;

    public int UnreadNotificationsCount => _badgeService?.UnreadCount ?? 0;

    public bool HasUnreadNotifications => _badgeService?.HasUnread ?? false;

    public string UnreadNotificationsBadgeText => _badgeService?.BadgeText ?? string.Empty;

    public string NotificationsBellAccessibilityDescription =>
        HasUnreadNotifications
            ? $"Mở Trung tâm thông báo, có {UnreadNotificationsBadgeText} thông báo chưa xem"
            : "Mở Trung tâm thông báo";

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    private void OnBadgeServicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(UnreadNotificationsCount));
        OnPropertyChanged(nameof(HasUnreadNotifications));
        OnPropertyChanged(nameof(UnreadNotificationsBadgeText));
        OnPropertyChanged(nameof(NotificationsBellAccessibilityDescription));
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
        // the spinner stuck. Only an in-flight full load for the SAME family blocks a refresh.
        if (IsLoading && IsDisplayedFamilyCurrent())
        {
            IsRefreshing = false;
            return;
        }

        await LoadCoreAsync(refresh: true);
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

        var zone = FamilyCalendar.Resolve(_appState.TimeZone);
        var now = Now();
        var today = FamilyCalendar.Today(now, _appState.TimeZone);
        GreetingText = Greeting(TimeZoneInfo.ConvertTime(now, zone));
        TodayText = $"Hôm nay, {VietnameseFormat.DateLong(today)}";
        ErrorMessage = string.Empty;
        Guid? familyId = null;

        try
        {
            if (!_appState.IsLinked)
            {
                _displayedFamilyId = null;
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                _badgeService?.Reset();
                Apply(null, zone);
                return;
            }

            familyId = _appState.FamilyId;
            if (_displayedFamilyId != familyId)
            {
                _displayedFamilyId = familyId;
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                _badgeService?.Reset();
                Apply(null, zone);
            }

            var daysTask = _data.GetDailyAsync(today, today, effectiveToken);
            var badgeTask = _badgeService is not null
                ? _badgeService.RefreshAsync(effectiveToken)
                : Task.CompletedTask;

            IReadOnlyList<DailySummaryDto> days;
            try
            {
                days = await daysTask;
            }
            finally
            {
                await badgeTask;
            }

            if (generation != _loadGeneration)
                return;

            if (!_appState.IsLinked || _appState.FamilyId != familyId)
            {
                _displayedFamilyId = _appState.IsLinked ? _appState.FamilyId : null;
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                if (!_appState.IsLinked)
                    _badgeService?.Reset();
                Apply(null, zone);
                return;
            }

            _cache.MergeDaily(days);
            Apply(days.FirstOrDefault(d => d.LocalDate == today), zone);
            IsShowingCachedData = false;
            CachedBannerText = string.Empty;
        }
        catch (OperationCanceledException) when (effectiveToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            if (generation != _loadGeneration || (_appState.IsLinked && _appState.FamilyId != familyId))
                return;

            if (CloudErrors.IsUnauthorized(exception))
            {
                await _session.HandleUnauthorizedAsync(exception);
                if (!_appState.IsLinked)
                {
                    _badgeService?.Reset();
                }
                else
                {
                    return;
                }
            }

            ErrorMessage = CloudErrors.Describe(exception);

            if (_appState.IsLinked
                && _appState.FamilyId == familyId
                && _cache.TryGetDaily(out var cached, out var savedAt)
                && cached.FirstOrDefault(d => d.LocalDate == today) is { } cachedToday)
            {
                Apply(cachedToday, zone);
                IsShowingCachedData = true;
                CachedBannerText =
                    $"Đang xem dữ liệu lưu lúc {VietnameseFormat.DateTimeLocal(savedAt, zone)}.";
            }
            else
            {
                Apply(null, zone);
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

    private bool IsDisplayedFamilyCurrent() =>
        _appState.IsLinked
            ? _displayedFamilyId == _appState.FamilyId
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

    private DateTimeOffset Now() => _clock?.Invoke() ?? DateTimeOffset.UtcNow;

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
