using EduFocus.Cloud.Contracts.Reports;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Tests.TestSupport;

namespace EduFocus.Parent.Tests.Presentation;

public sealed class SessionReportViewModelTests
{
    private static readonly DateOnly LocalDate = new(2026, 11, 17);
    private static readonly Guid SessionId = Guid.NewGuid();
    private static readonly Guid ReportId = Guid.NewGuid();

    [Fact]
    public async Task Loads_a_report_by_its_notification_reference()
    {
        var harness = new ScreenHarness();
        harness.Api.SessionReportSummaries =
        [
            new SessionReportSummaryDto(
                ReportId,
                SessionId,
                LocalDate,
                new DateTimeOffset(2026, 11, 17, 1, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 11, 17, 1, 30, 0, TimeSpan.Zero),
                SessionReportStatus.Completed,
                SessionReportTrigger.Manual,
                1800,
                2,
                1,
                false,
                true,
                new[] { "Code.exe", "Chrome" },
                new[] { "youtube.com" })
        ];
        harness.Api.SessionReportDetailResult = Detail();

        var viewModel = harness.SessionReport();
        await viewModel.LoadByReportIdAsync(ReportId);

        var range = Assert.Single(harness.Api.SessionReportRequests);
        Assert.Equal(new DateOnly(2026, 10, 18), range.From);
        Assert.Equal(new DateOnly(2026, 11, 17), range.To);
        Assert.Equal(SessionId, Assert.Single(harness.Api.SessionReportDetailRequests));

        Assert.True(viewModel.HasReport);
        Assert.Contains("17/11", viewModel.DateText);
        Assert.Equal("08:00 - 08:30", viewModel.TimeRangeText);
        Assert.Equal("Hoàn thành", viewModel.StatusText);
        Assert.Contains("lịch học", viewModel.TriggerText);
        Assert.Equal("30 phút", viewModel.TrackedText);
        Assert.Equal("2 ứng dụng", viewModel.AppSummaryText);
        Assert.Equal("1 trang web", viewModel.WebsiteSummaryText);
        Assert.True(viewModel.HasApps);
        Assert.True(viewModel.HasWebsites);
        Assert.True(viewModel.HasWebsitesTruncated);
        Assert.Equal("Code.exe", viewModel.Apps[0].Name);
        Assert.Equal("15 phút", viewModel.Apps[0].DurationText);
        Assert.Equal(1, viewModel.Apps[0].BarFraction);
        Assert.Equal("youtube.com", viewModel.Websites[0].Name);
    }

    [Fact]
    public async Task Missing_report_shows_a_friendly_message()
    {
        var harness = new ScreenHarness();

        var viewModel = harness.SessionReport();
        await viewModel.LoadByReportIdAsync(Guid.NewGuid());

        Assert.False(viewModel.HasReport);
        Assert.True(viewModel.HasError);
        Assert.Contains("không còn tồn tại", viewModel.ErrorMessage);
        Assert.Empty(harness.Api.SessionReportDetailRequests);
    }

    [Fact]
    public async Task Report_not_found_on_server_shows_a_friendly_message()
    {
        var harness = new ScreenHarness();
        harness.Api.SessionReportDetailError = new CloudApiException(
            404,
            "not_found",
            "Không tìm thấy.");

        var viewModel = harness.SessionReport();
        await viewModel.LoadBySessionIdAsync(SessionId);

        Assert.False(viewModel.HasReport);
        Assert.Contains("đã bị xoá", viewModel.ErrorMessage);
    }

    [Fact]
    public async Task Delete_removes_the_report_and_shows_the_deleted_state()
    {
        var harness = new ScreenHarness();
        harness.Api.SessionReportDetailResult = Detail();

        var viewModel = harness.SessionReport();
        await viewModel.LoadBySessionIdAsync(SessionId);
        await viewModel.DeleteCommand.ExecuteAsync(null);

        Assert.Equal(SessionId, Assert.Single(harness.Api.DeletedSessionReports));
        Assert.True(viewModel.WasDeleted);
        Assert.False(viewModel.HasReport);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public async Task Delete_failure_keeps_the_report_visible()
    {
        var harness = new ScreenHarness();
        harness.Api.SessionReportDetailResult = Detail();
        harness.Api.DeleteSessionReportError = new HttpRequestException("offline");

        var viewModel = harness.SessionReport();
        await viewModel.LoadBySessionIdAsync(SessionId);
        await viewModel.DeleteCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasReport);
        Assert.False(viewModel.WasDeleted);
        Assert.True(viewModel.HasError);
    }

    [Fact]
    public async Task Delete_of_an_already_removed_report_clears_the_stale_screen()
    {
        var harness = new ScreenHarness();
        harness.Api.SessionReportDetailResult = Detail();
        harness.Api.DeleteSessionReportError = new CloudApiException(404, "not_found", "Không tìm thấy.");

        var viewModel = harness.SessionReport();
        await viewModel.LoadBySessionIdAsync(SessionId);
        await viewModel.DeleteCommand.ExecuteAsync(null);

        Assert.False(viewModel.HasReport);
        Assert.True(viewModel.WasDeleted);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public async Task A_slower_load_cannot_overwrite_a_newer_report()
    {
        var harness = new ScreenHarness();
        var firstSessionId = Guid.NewGuid();
        var secondSessionId = Guid.NewGuid();
        var firstLoad = new TaskCompletionSource<SessionReportDetailDto>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var secondLoad = new TaskCompletionSource<SessionReportDetailDto>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Api.SessionReportDetailHandler = sessionId =>
            sessionId == firstSessionId ? firstLoad.Task : secondLoad.Task;

        var viewModel = harness.SessionReport();
        var first = viewModel.LoadBySessionIdAsync(firstSessionId);
        var second = viewModel.LoadBySessionIdAsync(secondSessionId);

        secondLoad.SetResult(Detail(secondSessionId, "Second.exe"));
        await second;
        firstLoad.SetResult(Detail(firstSessionId, "First.exe"));
        await first;

        Assert.True(viewModel.HasReport);
        Assert.Equal("Second.exe", Assert.Single(viewModel.Apps).Name);
        Assert.False(viewModel.IsLoading);
    }

    [Fact]
    public async Task Delete_is_blocked_while_a_report_is_loading()
    {
        var harness = new ScreenHarness();
        var pending = new TaskCompletionSource<SessionReportDetailDto>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Api.SessionReportDetailHandler = _ => pending.Task;

        var viewModel = harness.SessionReport();
        var load = viewModel.LoadBySessionIdAsync(SessionId);

        Assert.True(viewModel.IsLoading);
        Assert.False(viewModel.CanDelete);
        await viewModel.DeleteCommand.ExecuteAsync(null);
        Assert.Empty(harness.Api.DeletedSessionReports);

        pending.SetResult(Detail());
        await load;

        Assert.True(viewModel.CanDelete);
    }

    [Fact]
    public async Task Retry_after_a_failed_load_requests_the_same_session_again()
    {
        var harness = new ScreenHarness();
        harness.Api.SessionReportDetailError = new HttpRequestException("offline");

        var viewModel = harness.SessionReport();
        await viewModel.LoadBySessionIdAsync(SessionId);

        Assert.True(viewModel.HasError);
        Assert.Equal(SessionId, Assert.Single(harness.Api.SessionReportDetailRequests));

        harness.Api.SessionReportDetailError = null;
        harness.Api.SessionReportDetailResult = Detail();

        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(2, harness.Api.SessionReportDetailRequests.Count);
        Assert.Equal(SessionId, harness.Api.SessionReportDetailRequests[1]);
        Assert.True(viewModel.HasReport);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public async Task Report_with_missing_activity_lists_still_loads()
    {
        var harness = new ScreenHarness();
        harness.Api.SessionReportDetailResult = Detail() with { Apps = null!, Websites = null! };

        var viewModel = harness.SessionReport();
        await viewModel.LoadBySessionIdAsync(SessionId);

        Assert.True(viewModel.HasReport);
        Assert.False(viewModel.HasError);
        Assert.False(viewModel.HasApps);
        Assert.False(viewModel.HasWebsites);
        Assert.Empty(viewModel.Apps);
        Assert.Empty(viewModel.Websites);
    }

    [Fact]
    public async Task Refresh_before_any_load_does_nothing()
    {
        var harness = new ScreenHarness();

        var viewModel = harness.SessionReport();
        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.False(viewModel.HasError);
        Assert.False(viewModel.IsLoading);
        Assert.Empty(harness.Api.SessionReportRequests);
        Assert.Empty(harness.Api.SessionReportDetailRequests);
    }

    [Fact]
    public async Task Unlinked_state_clears_the_report()
    {
        var harness = new ScreenHarness();
        harness.State.IsLinked = false;

        var viewModel = harness.SessionReport();
        await viewModel.LoadBySessionIdAsync(SessionId);

        Assert.False(viewModel.HasReport);
        Assert.False(viewModel.HasError);
        Assert.True(viewModel.ShowEmptyState);
    }

    [Fact]
    public async Task LoadByReportIdAsync_paginates_past_first_200_sessions_and_notifies_ShowEmptyState_on_error()
    {
        var harness = new ScreenHarness();
        var targetReportId = Guid.NewGuid();
        var targetSessionId = Guid.NewGuid();

        var allSummaries = Enumerable.Range(0, 245)
            .Select(i => TestSummaries.Session(
                LocalDate,
                reportId: i == 240 ? targetReportId : Guid.NewGuid(),
                sessionId: i == 240 ? targetSessionId : Guid.NewGuid()))
            .ToList();
        harness.Api.SessionReportSummaries = allSummaries;
        harness.Api.SessionReportDetailResult = Detail(targetSessionId, "PaginatedApp.exe");

        var viewModel = harness.SessionReport();
        await viewModel.LoadByReportIdAsync(targetReportId);

        Assert.Equal(2, harness.Api.SessionReportRequests.Count);
        Assert.True(viewModel.HasReport);
        Assert.Equal("PaginatedApp.exe", Assert.Single(viewModel.Apps).Name);

        var notifiedProps = new List<string?>();
        viewModel.PropertyChanged += (_, args) => notifiedProps.Add(args.PropertyName);
        viewModel.ErrorMessage = "Lỗi thử nghiệm";
        Assert.Contains(nameof(SessionReportViewModel.ShowEmptyState), notifiedProps);
    }

    [Fact]
    public async Task Displays_yawn_gaze_and_drowsy_badges_when_session_metrics_are_present()
    {
        var harness = new ScreenHarness();
        harness.Api.SessionReportDetailResult = new SessionReportDetailDto(
            ReportId,
            SessionId,
            LocalDate,
            new DateTimeOffset(2026, 11, 17, 1, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 17, 1, 30, 0, TimeSpan.Zero),
            SessionReportStatus.Completed,
            SessionReportTrigger.Manual,
            1800,
            false,
            false,
            [new SessionReportItemDto("Code.exe", 900)],
            [],
            YawnCount: 5,
            DrowsySeconds: 120,
            GazeDistractedSeconds: 180);

        var viewModel = harness.SessionReport();
        await viewModel.LoadBySessionIdAsync(SessionId);

        Assert.True(viewModel.HasAttentionMetrics);
        Assert.True(viewModel.HasYawns);
        Assert.True(viewModel.HasGazeDistracted);
        Assert.True(viewModel.HasDrowsyDuration);
        Assert.Equal("Ngáp 5 lần", viewModel.YawnBadgeText);
        Assert.Equal("Liếc mắt 3 phút", viewModel.GazeDistractedText);
        Assert.Equal("Mỏi mắt 2 phút", viewModel.DrowsyDurationText);
    }

    private static SessionReportDetailDto Detail() =>
        new(
            ReportId,
            SessionId,
            LocalDate,
            new DateTimeOffset(2026, 11, 17, 1, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 17, 1, 30, 0, TimeSpan.Zero),
            SessionReportStatus.Completed,
            SessionReportTrigger.Schedule,
            1800,
            false,
            true,
            [
                new SessionReportItemDto("Code.exe", 900),
                new SessionReportItemDto("chrome.exe", 600)
            ],
            [new SessionReportItemDto("youtube.com", 300)]);

    private static SessionReportDetailDto Detail(Guid sessionId, string appName) =>
        new(
            ReportId,
            sessionId,
            LocalDate,
            new DateTimeOffset(2026, 11, 17, 1, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 11, 17, 1, 30, 0, TimeSpan.Zero),
            SessionReportStatus.Completed,
            SessionReportTrigger.Schedule,
            1800,
            false,
            false,
            [new SessionReportItemDto(appName, 900)],
            []);
}
