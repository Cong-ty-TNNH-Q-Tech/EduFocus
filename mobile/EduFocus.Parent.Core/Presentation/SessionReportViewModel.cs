using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EduFocus.Cloud.Contracts.Reports;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Parent.Core.Services;

namespace EduFocus.Parent.Core.Presentation;

public sealed class SessionReportActivityItem
{
    public SessionReportActivityItem(SessionReportItemDto item, int maxSeconds)
    {
        Name = item.Name;
        DurationText = VietnameseFormat.Duration(item.Seconds);
        BarFraction = maxSeconds > 0
            ? Math.Clamp((double)item.Seconds / maxSeconds, 0, 1)
            : 0;
    }

    public string Name { get; }

    public string DurationText { get; }

    public double BarFraction { get; }
}

public sealed partial class SessionReportViewModel(
    IParentDataService data,
    AppState appState,
    SessionExpiryService session,
    Func<DateTimeOffset>? clock = null) : ObservableObject
{
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private bool _hasReport;
    [ObservableProperty] private bool _isDeleting;
    [ObservableProperty] private bool _wasDeleted;
    [ObservableProperty] private string _dateText = string.Empty;
    [ObservableProperty] private string _timeRangeText = string.Empty;
    [ObservableProperty] private string _statusText = string.Empty;
    [ObservableProperty] private string _triggerText = string.Empty;
    [ObservableProperty] private string _trackedText = "-";
    [ObservableProperty] private string _appSummaryText = string.Empty;
    [ObservableProperty] private string _websiteSummaryText = string.Empty;
    [ObservableProperty] private string _appsTruncatedText = string.Empty;
    [ObservableProperty] private string _websitesTruncatedText = string.Empty;
    [ObservableProperty] private bool _hasAppsTruncated;
    [ObservableProperty] private bool _hasWebsitesTruncated;
    [ObservableProperty] private IReadOnlyList<SessionReportActivityItem> _apps = [];
    [ObservableProperty] private IReadOnlyList<SessionReportActivityItem> _websites = [];
    [ObservableProperty] private bool _hasApps;
    [ObservableProperty] private bool _hasWebsites;
    [ObservableProperty] private bool _hasAttentionMetrics;
    [ObservableProperty] private bool _hasYawns;
    [ObservableProperty] private bool _hasGazeDistracted;
    [ObservableProperty] private bool _hasDrowsyDuration;
    [ObservableProperty] private string _yawnBadgeText = string.Empty;
    [ObservableProperty] private string _gazeDistractedText = string.Empty;
    [ObservableProperty] private string _drowsyDurationText = string.Empty;

    private Guid? _reportId;
    private Guid? _sessionId;
    private int _loadGeneration;

    public bool HasError => ErrorMessage.Length > 0;

    public bool ShowEmptyState => !IsLoading && !HasReport && !HasError && !WasDeleted;

    public bool CanDelete => HasReport && !IsLoading && !IsDeleting;

    public const int LookupPageSize = 200;
    public const int MaxLookupPages = 10;

    partial void OnErrorMessageChanged(string value)
    {
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(ShowEmptyState));
    }

    partial void OnHasReportChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(CanDelete));
    }

    partial void OnIsLoadingChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(CanDelete));
    }

    partial void OnWasDeletedChanged(bool value) =>
        OnPropertyChanged(nameof(ShowEmptyState));

    partial void OnIsDeletingChanged(bool value) =>
        OnPropertyChanged(nameof(CanDelete));

    public async Task LoadByReportIdAsync(Guid reportId)
    {
        _reportId = reportId;
        _sessionId = null;
        await LoadCoreAsync(reportId, sessionId: null);
    }

    public async Task LoadBySessionIdAsync(Guid sessionId)
    {
        _sessionId = sessionId;
        _reportId = null;
        await LoadCoreAsync(reportId: null, sessionId);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        if (IsLoading || IsDeleting)
            return;

        if (_reportId is null && _sessionId is null)
            return;

        await LoadCoreAsync(_reportId, _sessionId);
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (IsDeleting || IsLoading || !HasReport)
            return;

        var sessionId = _sessionId;
        if (sessionId is null)
            return;

        IsDeleting = true;
        ErrorMessage = string.Empty;
        try
        {
            await data.DeleteSessionReportAsync(sessionId.Value);
            ForgetIdentity();
            WasDeleted = true;
        }
        catch (Exception exception)
        {
            if (CloudErrors.IsUnauthorized(exception))
            {
                await session.HandleUnauthorizedAsync(exception);
                ErrorMessage = CloudErrors.Describe(exception);
            }
            else if (exception is CloudApiException { StatusCode: 404 })
            {
                ForgetIdentity();
                WasDeleted = true;
            }
            else
            {
                ErrorMessage = CloudErrors.Describe(exception);
            }
        }
        finally
        {
            IsDeleting = false;
        }
    }

    private async Task LoadCoreAsync(Guid? reportId, Guid? sessionId)
    {
        var generation = ++_loadGeneration;
        ClearReport();
        IsLoading = true;
        ErrorMessage = string.Empty;
        WasDeleted = false;

        try
        {
            if (!appState.IsLinked)
            {
                ClearReport();
                return;
            }

            if (reportId is { } id)
            {
                var today = FamilyCalendar.Today(
                    clock?.Invoke() ?? DateTimeOffset.UtcNow,
                    appState.TimeZone);
                var from = today.AddDays(-30);
                SessionReportSummaryDto? summary = null;

                for (var pageIndex = 0; pageIndex < MaxLookupPages; pageIndex++)
                {
                    var summaries = await data.GetSessionReportsPageAsync(
                        from,
                        today,
                        LookupPageSize,
                        pageIndex * LookupPageSize);
                    if (generation != _loadGeneration)
                        return;

                    summary = summaries.FirstOrDefault(report => report.Id == id);
                    if (summary is not null || summaries.Count < LookupPageSize)
                        break;
                }

                if (summary is null)
                {
                    ClearReport();
                    ErrorMessage = "Báo cáo không còn tồn tại hoặc đã hết thời gian lưu.";
                    return;
                }

                sessionId = summary.SessionId;
            }

            if (sessionId is null)
            {
                ClearReport();
                ErrorMessage = "Không tìm thấy báo cáo phiên học.";
                return;
            }

            var familyId = appState.FamilyId;
            var report = await data.GetSessionReportAsync(sessionId.Value);
            if (generation != _loadGeneration)
                return;

            if (!appState.IsLinked || appState.FamilyId != familyId)
            {
                ClearReport();
                return;
            }

            ApplyReport(report);
        }
        catch (Exception exception)
        {
            if (generation != _loadGeneration)
                return;

            if (CloudErrors.IsUnauthorized(exception))
                await session.HandleUnauthorizedAsync(exception);

            if (generation != _loadGeneration)
                return;

            ClearReport();
            ErrorMessage = exception is CloudApiException { StatusCode: 404 }
                ? "Báo cáo không còn tồn tại hoặc đã bị xoá."
                : CloudErrors.Describe(exception);
        }
        finally
        {
            if (generation == _loadGeneration)
                IsLoading = false;
        }
    }

    private void ApplyReport(SessionReportDetailDto report)
    {
        _sessionId = report.SessionId;
        var zone = FamilyCalendar.Resolve(appState.TimeZone);
        var started = TimeZoneInfo.ConvertTime(report.StartedAtUtc, zone);
        var ended = TimeZoneInfo.ConvertTime(report.EndedAtUtc, zone);
        var appItems = (report.Apps ?? []).Where(item => item is not null).ToList();
        var websiteItems = (report.Websites ?? []).Where(item => item is not null).ToList();

        DateText = VietnameseFormat.DateLong(report.LocalDate);
        TimeRangeText = $"{started.Hour:00}:{started.Minute:00} - {ended.Hour:00}:{ended.Minute:00}";
        StatusText = report.Status switch
        {
            SessionReportStatus.Completed => "Hoàn thành",
            SessionReportStatus.Aborted => "Đã dừng",
            SessionReportStatus.Interrupted => "Bị gián đoạn",
            _ => "Không rõ",
        };
        TriggerText = report.Trigger switch
        {
            SessionReportTrigger.Manual => "Do phụ huynh bắt đầu",
            SessionReportTrigger.Schedule => "Theo lịch học",
            SessionReportTrigger.Recovery => "Khôi phục sau khi mất kết nối",
            _ => "Không rõ",
        };
        TrackedText = VietnameseFormat.Duration(report.TrackedSeconds);
        AppSummaryText = $"{appItems.Count} ứng dụng";
        WebsiteSummaryText = $"{websiteItems.Count} trang web";
        HasAppsTruncated = report.AppsTruncated;
        HasWebsitesTruncated = report.WebsitesTruncated;
        AppsTruncatedText = report.AppsTruncated
            ? "Danh sách ứng dụng đã được rút gọn."
            : string.Empty;
        WebsitesTruncatedText = report.WebsitesTruncated
            ? "Danh sách trang web đã được rút gọn."
            : string.Empty;

        var maxApps = appItems.Count == 0 ? 0 : appItems.Max(item => item.Seconds);
        var maxWebsites = websiteItems.Count == 0 ? 0 : websiteItems.Max(item => item.Seconds);
        Apps = appItems
            .Select(item => new SessionReportActivityItem(item, maxApps))
            .ToList();
        Websites = websiteItems
            .Select(item => new SessionReportActivityItem(item, maxWebsites))
            .ToList();
        HasApps = Apps.Count > 0;
        HasWebsites = Websites.Count > 0;
        HasYawns = report.YawnCount > 0;
        HasGazeDistracted = report.GazeDistractedSeconds > 0;
        HasDrowsyDuration = report.DrowsySeconds > 0;
        HasAttentionMetrics = HasYawns || HasGazeDistracted || HasDrowsyDuration;
        YawnBadgeText = HasYawns ? $"Ngáp {report.YawnCount} lần" : string.Empty;
        GazeDistractedText = HasGazeDistracted
            ? $"Liếc mắt {VietnameseFormat.Duration(report.GazeDistractedSeconds)}"
            : string.Empty;
        DrowsyDurationText = HasDrowsyDuration
            ? $"Mỏi mắt {VietnameseFormat.Duration(report.DrowsySeconds)}"
            : string.Empty;
        HasReport = true;
    }

    private void ClearReport()
    {
        HasReport = false;
        Apps = [];
        Websites = [];
        HasApps = false;
        HasWebsites = false;
        HasAppsTruncated = false;
        HasWebsitesTruncated = false;
        HasAttentionMetrics = false;
        HasYawns = false;
        HasGazeDistracted = false;
        HasDrowsyDuration = false;
        YawnBadgeText = string.Empty;
        GazeDistractedText = string.Empty;
        DrowsyDurationText = string.Empty;
    }

    private void ForgetIdentity()
    {
        ClearReport();
        _reportId = null;
        _sessionId = null;
    }
}
