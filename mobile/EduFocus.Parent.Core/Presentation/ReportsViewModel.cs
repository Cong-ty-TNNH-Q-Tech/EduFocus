using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Cloud.Contracts.Reports;
using EduFocus.Cloud.Contracts.Sync;

namespace EduFocus.Parent.Core.Presentation;

public sealed partial class ReportsViewModel(
    IParentDataService data,
    ParentDataCache cache,
    AppState appState,
    SessionExpiryService session,
    Func<DateTimeOffset>? clock = null) : ObservableObject
{
    public const int RangeDays = 7;
    public const int ExtendedRangeDays = 31;

    [ObservableProperty] private int _selectedRangeDays = RangeDays;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _isRefreshing;
    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private bool _isShowingCachedData;
    [ObservableProperty] private string _cachedBannerText = string.Empty;
    [ObservableProperty] private IReadOnlyList<ReportDayItem> _days = [];
    [ObservableProperty] private IReadOnlyList<ChartBarItem> _chartBars = [];
    [ObservableProperty] private bool _hasDays;
    [ObservableProperty] private IReadOnlyList<RecentSessionItem> _sessions = [];
    [ObservableProperty] private bool _hasSessions;
    [ObservableProperty] private IReadOnlyList<object> _reportItems = [];
    [ObservableProperty] private string _sessionsCountText = string.Empty;
    [ObservableProperty] private string _sessionsErrorMessage = string.Empty;
    [ObservableProperty] private bool _showEmptyState;
    [ObservableProperty] private string _rangeText = string.Empty;
    [ObservableProperty] private string _totalStudyText = "—";
    [ObservableProperty] private string _averageStudyText = "—";
    [ObservableProperty] private bool _hasSelection;
    [ObservableProperty] private string _selectedDateText = string.Empty;
    [ObservableProperty] private string _selectedStudyText = "—";
    [ObservableProperty] private string _selectedAttentionText = "—";
    [ObservableProperty] private string _selectedCoverageText = "—";
    [ObservableProperty] private string _selectedBlockedText = "—";
    [ObservableProperty] private string _selectedYawnText = "0 lần";
    [ObservableProperty] private string _selectedGazeDistractedText = "—";
    [ObservableProperty] private string _selectedDrowsyText = "—";
    [ObservableProperty] private bool _selectedHasFatigueMetrics;
    [ObservableProperty] private double _selectedAttentionPercentValue;
    [ObservableProperty] private double _selectedCoveragePercentValue;
    [ObservableProperty] private bool _selectedShowCoverageWarning;

    public bool HasError => ErrorMessage.Length > 0;

    public bool HasSessionsError => SessionsErrorMessage.Length > 0;

    public bool IsSevenDayRange => SelectedRangeDays == RangeDays;

    public bool IsThirtyOneDayRange => SelectedRangeDays == ExtendedRangeDays;

    public string RangeTitleText => $"{SelectedRangeDays} ngày gần nhất";

    public string TotalLabelText => $"Tổng {SelectedRangeDays} ngày";

    public string ChartPillText => $"{SelectedRangeDays} ngày";

    private DateOnly? _selectedDate;
    private Guid? _displayedFamilyId;
    private CancellationTokenSource? _activeLoadCts;
    private int _loadGeneration;

    partial void OnSelectedRangeDaysChanged(int value)
    {
        OnPropertyChanged(nameof(IsSevenDayRange));
        OnPropertyChanged(nameof(IsThirtyOneDayRange));
        OnPropertyChanged(nameof(RangeTitleText));
        OnPropertyChanged(nameof(TotalLabelText));
        OnPropertyChanged(nameof(ChartPillText));
    }

    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));

    partial void OnSessionsErrorMessageChanged(string value) =>
        OnPropertyChanged(nameof(HasSessionsError));

    public async Task LoadAsync(DateOnly? focusDate = null, CancellationToken cancellationToken = default)
    {
        if ((IsLoading || IsRefreshing) && focusDate is null && IsDisplayedFamilyCurrent())
            return;

        await LoadCoreAsync(
            refresh: false,
            focusDate,
            explicitFocusDate: focusDate is not null,
            cancellationToken);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task SelectSevenDaysAsync() => SetRangeDaysAsync(RangeDays);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task SelectThirtyOneDaysAsync() => SetRangeDaysAsync(ExtendedRangeDays);

    public async Task SetRangeDaysAsync(int days, CancellationToken cancellationToken = default)
    {
        var normalized = days >= ExtendedRangeDays ? ExtendedRangeDays : RangeDays;
        if (SelectedRangeDays == normalized
            && IsDisplayedFamilyCurrent()
            && (HasDays || HasSessions || IsLoading || IsRefreshing))
        {
            return;
        }

        SelectedRangeDays = normalized;
        await LoadCoreAsync(
            refresh: false,
            focusDate: IsDisplayedFamilyCurrent() ? _selectedDate : null,
            explicitFocusDate: false,
            cancellationToken);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        // RefreshView sets IsRefreshing before it invokes this command, so a
        // guard on IsRefreshing would swallow every pull-to-refresh and leave
        // the spinner stuck. Only an in-flight full load FOR THE CURRENT FAMILY
        // blocks a refresh (#236).
        if (IsLoading && IsDisplayedFamilyCurrent())
        {
            IsRefreshing = false;
            return;
        }

        await LoadCoreAsync(
            refresh: true,
            focusDate: IsDisplayedFamilyCurrent() ? _selectedDate : null,
            explicitFocusDate: false,
            CancellationToken.None);
    }

    [RelayCommand]
    private void Select(ReportDayItem? item)
    {
        if (item is null)
            return;

        _selectedDate = item.Date;
        SelectedDateText = item.DateText;
        SelectedStudyText = item.StudyText;
        SelectedAttentionText = item.AttentionText;
        SelectedCoverageText = item.CoverageText;
        SelectedBlockedText = item.BlockedText;
        SelectedYawnText = item.YawnText;
        SelectedGazeDistractedText = item.GazeDistractedText;
        SelectedDrowsyText = item.DrowsyText;
        SelectedHasFatigueMetrics = item.HasFatigueMetrics;
        SelectedAttentionPercentValue = Fraction(item.Summary.AttentionPercent);
        SelectedCoveragePercentValue = Fraction(item.Summary.CoveragePercent);
        SelectedShowCoverageWarning = item.ShowCoverageWarning;
        HasSelection = true;
    }

    private async Task LoadCoreAsync(
        bool refresh,
        DateOnly? focusDate,
        bool explicitFocusDate,
        CancellationToken cancellationToken)
    {
        var generation = ++_loadGeneration;
        if (focusDate is not null)
            _selectedDate = focusDate;

        CancelSafely(_activeLoadCts);
        using var loadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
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

        var rangeDays = SelectedRangeDays >= ExtendedRangeDays ? ExtendedRangeDays : RangeDays;
        var zone = FamilyCalendar.Resolve(appState.TimeZone);
        var today = FamilyCalendar.Today(clock?.Invoke() ?? DateTimeOffset.UtcNow, appState.TimeZone);
        var from = today.AddDays(-(rangeDays - 1));
        RangeText = $"Từ {VietnameseFormat.DateShort(from)} đến {VietnameseFormat.DateShort(today)}";
        ErrorMessage = string.Empty;
        SessionsErrorMessage = string.Empty;

        try
        {
            if (!appState.IsLinked)
            {
                _displayedFamilyId = null;
                _selectedDate = null;
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                ApplyDays([], from, today, focusDate: null);
                ApplySessions([], from, today);
                return;
            }

            var familyId = appState.FamilyId;
            if (_displayedFamilyId != familyId)
            {
                _displayedFamilyId = familyId;
                if (!explicitFocusDate)
                {
                    _selectedDate = null;
                    focusDate = null;
                }

                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                ApplyDays([], from, today, focusDate: null);
                ApplySessions([], from, today);
            }

            var daysTask = data.GetDailyAsync(from, today, effectiveToken);
            var sessionsTask = data.GetSessionReportsAsync(from, today, effectiveToken);

            IReadOnlyList<DailySummaryDto> days = [];
            IReadOnlyList<SessionReportSummaryDto> sessions = [];
            Exception? daysError = null;
            Exception? sessionsError = null;

            try
            {
                days = await daysTask;
            }
            catch (Exception exception)
            {
                daysError = exception;
            }

            try
            {
                sessions = await sessionsTask;
            }
            catch (Exception exception)
            {
                sessionsError = exception;
            }

            if (generation != _loadGeneration)
                return;

            if ((daysError is OperationCanceledException || sessionsError is OperationCanceledException)
                && effectiveToken.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return;
            }

            var unauthorizedException =
                daysError is not null && CloudErrors.IsUnauthorized(daysError)
                    ? daysError
                    : sessionsError is not null && CloudErrors.IsUnauthorized(sessionsError)
                        ? sessionsError
                        : null;
            if (unauthorizedException is not null)
            {
                await session.HandleUnauthorizedAsync(unauthorizedException, CancellationToken.None);
                if (!appState.IsLinked)
                    ErrorMessage = CloudErrors.SessionExpired;
            }

            if (!appState.IsLinked || appState.FamilyId != familyId)
            {
                _displayedFamilyId = appState.IsLinked ? appState.FamilyId : null;
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                ApplyDays([], from, today, focusDate);
                ApplySessions([], from, today);
                return;
            }

            if (daysError is null)
            {
                cache.MergeDaily(days);
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                ApplyDays(days, from, today, focusDate);
            }
            else
            {
                ErrorMessage = CloudErrors.Describe(daysError);
                if (cache.TryGetDaily(out var cached, out var savedAt))
                {
                    IsShowingCachedData = true;
                    CachedBannerText =
                        $"Đang xem dữ liệu lưu lúc {VietnameseFormat.DateTimeLocal(savedAt, zone)}.";
                    ApplyDays(cached, from, today, focusDate);
                }
                else
                {
                    IsShowingCachedData = false;
                    CachedBannerText = string.Empty;
                    ApplyDays([], from, today, focusDate);
                }
            }

            if (sessionsError is null)
            {
                ApplySessions(sessions, from, today);
            }
            else
            {
                SessionsErrorMessage =
                    $"Không tải được danh sách phiên học. {CloudErrors.Describe(sessionsError)}";
                ApplySessions([], from, today);
            }
        }
        catch (OperationCanceledException) when (generation != _loadGeneration && !cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            if (generation != _loadGeneration)
                return;

            if (CloudErrors.IsUnauthorized(exception))
                await session.HandleUnauthorizedAsync(exception, CancellationToken.None);

            ErrorMessage = CloudErrors.Describe(exception);
            if (appState.IsLinked && cache.TryGetDaily(out var cached, out var savedAt))
            {
                IsShowingCachedData = true;
                CachedBannerText =
                    $"Đang xem dữ liệu lưu lúc {VietnameseFormat.DateTimeLocal(savedAt, zone)}.";
                ApplyDays(cached, from, today, focusDate);
            }
            else
            {
                IsShowingCachedData = false;
                CachedBannerText = string.Empty;
                ApplyDays([], from, today, focusDate);
            }

            SessionsErrorMessage = string.Empty;
            ApplySessions([], from, today);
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

    private void ApplyDays(
        IReadOnlyList<DailySummaryDto> summaries,
        DateOnly from,
        DateOnly today,
        DateOnly? focusDate)
    {
        var ordered = summaries
            .Where(s => s.LocalDate >= from && s.LocalDate <= today)
            .GroupBy(s => s.LocalDate)
            .Select(group => group.OrderByDescending(s => s.GeneratedAtUtc).First())
            .OrderByDescending(s => s.LocalDate)
            .ToList();

        Days = ordered.Select(s => new ReportDayItem(s, today)).ToList();
        ChartBars = ordered
            .OrderBy(s => s.LocalDate)
            .Select(s => new ChartBarItem(VietnameseFormat.DateShort(s.LocalDate), s.StudySeconds, s.LocalDate == today))
            .ToList();
        HasDays = Days.Count > 0;
        TotalStudyText = ordered.Count == 0
            ? "—"
            : VietnameseFormat.Duration(ordered.Sum(s => s.StudySeconds));
        AverageStudyText = ordered.Count == 0
            ? "—"
            : VietnameseFormat.Duration((long)Math.Round(ordered.Average(s => (double)s.StudySeconds)));
        UpdateEmptyState();
        RebuildReportItems();

        var selection =
            (focusDate is { } focus ? Days.FirstOrDefault(d => d.Date == focus) : null)
            ?? Days.FirstOrDefault(d => d.IsToday)
            ?? (Days.Count > 0 ? Days[0] : null);

        if (selection is null)
        {
            HasSelection = false;
            _selectedDate = null;
            SelectedDateText = string.Empty;
            SelectedStudyText = "—";
            SelectedAttentionText = "—";
            SelectedCoverageText = "—";
            SelectedBlockedText = "—";
            SelectedYawnText = "0 lần";
            SelectedGazeDistractedText = "—";
            SelectedDrowsyText = "—";
            SelectedHasFatigueMetrics = false;
            SelectedAttentionPercentValue = 0;
            SelectedCoveragePercentValue = 0;
            SelectedShowCoverageWarning = false;
            return;
        }

        Select(selection);
    }

    private void ApplySessions(
        IReadOnlyList<SessionReportSummaryDto> summaries,
        DateOnly from,
        DateOnly today)
    {
        var zone = FamilyCalendar.Resolve(appState.TimeZone);
        var ordered = summaries
            .Where(s => s.LocalDate >= from && s.LocalDate <= today)
            .GroupBy(s => s.Id)
            .Select(group => group.OrderByDescending(s => s.StartedAtUtc).First())
            .OrderByDescending(s => s.StartedAtUtc)
            .Select(s => new RecentSessionItem(s, zone))
            .ToList();

        Sessions = ordered;
        HasSessions = ordered.Count > 0;
        SessionsCountText = ordered.Count switch
        {
            0 => string.Empty,
            1 => "1 phiên",
            _ => $"{ordered.Count} phiên",
        };
        UpdateEmptyState();
        RebuildReportItems();
    }

    private void RebuildReportItems()
    {
        if (Days.Count == 0 && Sessions.Count == 0)
        {
            ReportItems = [];
            return;
        }

        var items = new List<object>(Days.Count + Sessions.Count + 2);
        if (Days.Count > 0)
        {
            items.Add(new ReportSectionHeaderItem(
                "Từng ngày",
                "Chạm vào một ngày để xem chi tiết.",
                string.Empty));
            foreach (var day in Days)
            {
                items.Add(day);
            }
        }

        if (Sessions.Count > 0)
        {
            items.Add(new ReportSectionHeaderItem(
                "Phiên học gần đây",
                "Chạm vào một phiên để xem chi tiết.",
                SessionsCountText));
            foreach (var sessionItem in Sessions)
            {
                items.Add(sessionItem);
            }
        }

        ReportItems = items;
    }

    private void UpdateEmptyState() => ShowEmptyState = !HasDays && !HasSessions;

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

    private static double Fraction(double? percent) =>
        percent is { } value ? Math.Clamp(value / 100d, 0d, 1d) : 0d;
}

public sealed class RecentSessionItem
{
    public RecentSessionItem(SessionReportSummaryDto report, TimeZoneInfo zone)
    {
        ReportId = report.Id;
        SessionId = report.SessionId;

        var started = TimeZoneInfo.ConvertTime(report.StartedAtUtc, zone);
        var ended = TimeZoneInfo.ConvertTime(report.EndedAtUtc, zone);
        DateText = VietnameseFormat.DateLong(report.LocalDate);
        TimeRangeText = $"{started.Hour:00}:{started.Minute:00} - {ended.Hour:00}:{ended.Minute:00}";
        DurationText = VietnameseFormat.Duration(report.TrackedSeconds);
        StatusText = report.Status switch
        {
            SessionReportStatus.Completed => "Hoàn thành",
            SessionReportStatus.Aborted => "Đã dừng",
            SessionReportStatus.Interrupted => "Bị gián đoạn",
            _ => "Không rõ",
        };

        AppsText = BuildActivityText(
            "Ứng dụng",
            report.AppNames ?? [],
            report.AppCount,
            report.AppsTruncated);
        WebsitesText = BuildActivityText(
            "Tên miền",
            report.WebsiteNames ?? [],
            report.WebsiteCount,
            report.WebsitesTruncated);
        AttentionBadgesText = ReportDayItem.BuildFatigueSummary(
            report.YawnCount,
            report.GazeDistractedSeconds,
            report.DrowsySeconds);
        HasAttentionBadges = AttentionBadgesText.Length > 0;
    }

    public Guid ReportId { get; }

    public Guid SessionId { get; }

    public string DateText { get; }

    public string TimeRangeText { get; }

    public string DurationText { get; }

    public string AppsText { get; }

    public string WebsitesText { get; }

    public string AttentionBadgesText { get; }

    public bool HasAttentionBadges { get; }

    public string StatusText { get; }

    private static string BuildActivityText(
        string label,
        IReadOnlyList<string> names,
        int count,
        bool truncated)
    {
        if (names.Count == 0)
        {
            return count == 0
                ? $"{label}: không ghi nhận"
                : $"{label}: {count} mục";
        }

        var joined = string.Join(", ", names);
        var remaining = count - names.Count;
        var suffix = remaining > 0 ? $" +{remaining}" : string.Empty;
        if (truncated)
            suffix += " (rút gọn)";
        return $"{label}: {joined}{suffix}";
    }
}

public sealed record ReportSectionHeaderItem(
    string Title,
    string Subtitle,
    string BadgeText)
{
    public bool HasBadge => BadgeText.Length > 0;
}
