using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Tests.TestSupport;

namespace EduFocus.Parent.Tests.Presentation;

public sealed class ReportsViewModelTests
{
    [Fact]
    public async Task Requests_seven_days_and_orders_days_and_chart()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyResult =
        [
            TestSummaries.Daily(ScreenHarness.Today),
            TestSummaries.Daily(ScreenHarness.Today.AddDays(-6)),
            TestSummaries.Daily(ScreenHarness.Today.AddDays(-3)),
        ];

        var viewModel = harness.Reports();
        await viewModel.LoadAsync();

        var request = Assert.Single(harness.Api.DailyRequests);
        Assert.Equal(ScreenHarness.Today.AddDays(-6), request.From);
        Assert.Equal(ScreenHarness.Today, request.To);
        Assert.Equal(3, viewModel.Days.Count);
        Assert.Equal(ScreenHarness.Today, viewModel.Days[0].Date);
        Assert.True(viewModel.Days[0].IsToday);
        Assert.Equal(3, viewModel.ChartBars.Count);
        Assert.Equal("11/11", viewModel.ChartBars[0].Label);
        Assert.True(viewModel.ChartBars[^1].IsToday);
        Assert.True(viewModel.HasDays);
        Assert.True(viewModel.HasSelection);
        Assert.Contains("17/11", viewModel.SelectedDateText);
        Assert.Equal("2 giờ 15 phút", viewModel.SelectedStudyText);
        Assert.Equal("6 giờ 45 phút", viewModel.TotalStudyText);
        Assert.Equal("2 giờ 15 phút", viewModel.AverageStudyText);
        Assert.Equal(0.825, viewModel.SelectedAttentionPercentValue, 6);
        Assert.Equal(0.96, viewModel.SelectedCoveragePercentValue, 6);
    }

    [Fact]
    public async Task Focus_date_from_push_selects_that_day()
    {
        var harness = new ScreenHarness();
        var focus = ScreenHarness.Today.AddDays(-5);
        harness.Api.DailyResult =
        [
            TestSummaries.Daily(ScreenHarness.Today),
            TestSummaries.Daily(focus, studySeconds: 3600),
        ];

        var viewModel = harness.Reports();
        await viewModel.LoadAsync(focus);

        Assert.True(viewModel.HasSelection);
        Assert.Contains("12/11", viewModel.SelectedDateText);
        Assert.Equal("1 giờ", viewModel.SelectedStudyText);
    }

    [Fact]
    public async Task Selected_day_exposes_coverage_warning()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyResult = [TestSummaries.Daily(ScreenHarness.Today, coverage: 38)];

        var viewModel = harness.Reports();
        await viewModel.LoadAsync();

        Assert.True(viewModel.SelectedShowCoverageWarning);
        Assert.Equal("38,0%", viewModel.SelectedCoverageText);
    }

    [Fact]
    public async Task Select_command_updates_details()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyResult =
        [
            TestSummaries.Daily(ScreenHarness.Today),
            TestSummaries.Daily(ScreenHarness.Today.AddDays(-1), studySeconds: 1800),
        ];

        var viewModel = harness.Reports();
        await viewModel.LoadAsync();
        viewModel.SelectCommand.Execute(viewModel.Days[1]);

        Assert.Equal("30 phút", viewModel.SelectedStudyText);
        Assert.Contains("16/11", viewModel.SelectedDateText);
    }

    [Fact]
    public async Task Error_falls_back_to_cached_days()
    {
        var harness = new ScreenHarness();
        harness.Cache.SaveDaily([TestSummaries.Daily(ScreenHarness.Today, studySeconds: 1800)]);
        harness.Api.DailyError = new HttpRequestException("offline");

        var viewModel = harness.Reports();
        await viewModel.LoadAsync();

        Assert.True(viewModel.HasError);
        Assert.True(viewModel.IsShowingCachedData);
        Assert.True(viewModel.HasDays);
        Assert.Equal("30 phút", viewModel.SelectedStudyText);
        Assert.NotEmpty(viewModel.CachedBannerText);
    }

    [Fact]
    public async Task Empty_range_shows_empty_state()
    {
        var harness = new ScreenHarness();

        var viewModel = harness.Reports();
        await viewModel.LoadAsync();

        Assert.False(viewModel.HasDays);
        Assert.True(viewModel.ShowEmptyState);
        Assert.False(viewModel.HasSelection);
    }

    [Fact]
    public async Task Requests_and_orders_recent_sessions()
    {
        var harness = new ScreenHarness();
        var older = TestSummaries.Session(
            ScreenHarness.Today,
            new DateTimeOffset(2026, 11, 17, 1, 0, 0, TimeSpan.Zero),
            trackedSeconds: 600,
            appCount: 1,
            websiteCount: 0,
            appNames: new[] { "Code.exe" },
            websiteNames: []);
        var newer = TestSummaries.Session(
            ScreenHarness.Today,
            new DateTimeOffset(2026, 11, 17, 9, 0, 0, TimeSpan.Zero));
        harness.Api.SessionReportSummaries = [older, newer];

        var viewModel = harness.Reports();
        await viewModel.LoadAsync();

        var request = Assert.Single(harness.Api.SessionReportRequests);
        Assert.Equal(ScreenHarness.Today.AddDays(-6), request.From);
        Assert.Equal(ScreenHarness.Today, request.To);
        Assert.Equal(2, viewModel.Sessions.Count);
        Assert.Equal(newer.Id, viewModel.Sessions[0].ReportId);
        Assert.Equal("Thứ Ba, 17/11", viewModel.Sessions[0].DateText);
        Assert.Equal("16:00 - 16:15", viewModel.Sessions[0].TimeRangeText);
        Assert.Equal("15 phút", viewModel.Sessions[0].DurationText);
        Assert.Equal("Ứng dụng: Code.exe, Chrome, Zalo", viewModel.Sessions[0].AppsText);
        Assert.Equal("Tên miền: youtube.com, google.com", viewModel.Sessions[0].WebsitesText);
        Assert.Equal("Hoàn thành", viewModel.Sessions[0].StatusText);
        Assert.Equal("2 phiên", viewModel.SessionsCountText);
        Assert.True(viewModel.HasSessions);
        Assert.False(viewModel.HasSessionsError);
        Assert.False(viewModel.ShowEmptyState);
    }

    [Fact]
    public void Session_list_shows_all_app_and_domain_names()
    {
        var report = TestSummaries.Session(
            ScreenHarness.Today,
            appCount: 5,
            websiteCount: 4,
            appNames: new[] { "Code.exe", "Chrome", "Zalo", "Discord", "Teams" },
            websiteNames: new[] { "youtube.com", "google.com", "facebook.com", "github.com" });

        var item = new RecentSessionItem(report, TimeZoneInfo.Utc);

        Assert.Equal(
            "Ứng dụng: Code.exe, Chrome, Zalo, Discord, Teams",
            item.AppsText);
        Assert.Equal(
            "Tên miền: youtube.com, google.com, facebook.com, github.com",
            item.WebsitesText);
    }

    [Fact]
    public async Task Sessions_show_without_daily_summaries()
    {
        var harness = new ScreenHarness();
        harness.Api.SessionReportSummaries = [TestSummaries.Session(ScreenHarness.Today)];

        var viewModel = harness.Reports();
        await viewModel.LoadAsync();

        Assert.False(viewModel.HasDays);
        Assert.True(viewModel.HasSessions);
        Assert.False(viewModel.ShowEmptyState);
        Assert.Single(viewModel.Sessions);
    }

    [Fact]
    public async Task Session_list_error_keeps_daily_reports()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyResult = [TestSummaries.Daily(ScreenHarness.Today)];
        harness.Api.SessionReportListError = new HttpRequestException("offline");

        var viewModel = harness.Reports();
        await viewModel.LoadAsync();

        Assert.True(viewModel.HasDays);
        Assert.Equal("2 giờ 15 phút", viewModel.SelectedStudyText);
        Assert.False(viewModel.HasSessions);
        Assert.True(viewModel.HasSessionsError);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public async Task Session_list_survives_a_daily_report_error()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyError = new HttpRequestException("offline");
        harness.Api.SessionReportSummaries = [TestSummaries.Session(ScreenHarness.Today)];

        var viewModel = harness.Reports();
        await viewModel.LoadAsync();

        Assert.True(viewModel.HasError);
        Assert.False(viewModel.HasDays);
        Assert.True(viewModel.HasSessions);
        Assert.Single(viewModel.Sessions);
        Assert.False(viewModel.HasSessionsError);
    }

    [Fact]
    public async Task Session_list_unauthorized_clears_link()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyResult = [TestSummaries.Daily(ScreenHarness.Today)];
        harness.Api.SessionReportListError = new CloudApiException(401, "invalid_token", "Hết phiên.");
        var raised = 0;
        harness.Session.Expired += () => raised++;

        var viewModel = harness.Reports();
        await viewModel.LoadAsync();

        Assert.Equal(1, raised);
        Assert.False(harness.State.IsLinked);
        Assert.True(viewModel.HasError);
    }

    [Fact]
    public async Task Pull_to_refresh_runs_when_refresh_view_already_set_flag()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyResult = [TestSummaries.Daily(ScreenHarness.Today)];
        harness.Api.SessionReportSummaries = [TestSummaries.Session(ScreenHarness.Today)];

        var viewModel = harness.Reports();
        // RefreshView flips IsRefreshing before executing the command; the
        // command must still load and reset the spinner.
        viewModel.IsRefreshing = true;
        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.Single(harness.Api.DailyRequests);
        Assert.True(viewModel.HasDays);
        Assert.True(viewModel.HasSessions);
        Assert.False(viewModel.IsRefreshing);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public async Task Unauthorized_clears_link()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyError = new CloudApiException(401, "invalid_token", "Hết phiên.");
        var raised = 0;
        harness.Session.Expired += () => raised++;

        var viewModel = harness.Reports();
        await viewModel.LoadAsync();

        Assert.Equal(1, raised);
        Assert.False(harness.State.IsLinked);
        Assert.True(viewModel.HasError);
    }

    [Fact]
    public async Task Supports_31_day_range_and_virtualized_report_items_without_lag()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyResult = Enumerable.Range(0, ReportsViewModel.ExtendedRangeDays)
            .Select(offset => TestSummaries.Daily(ScreenHarness.Today.AddDays(-offset), studySeconds: 2700))
            .ToList();
        harness.Api.SessionReportSummaries = Enumerable.Range(0, 93)
            .Select(index => TestSummaries.Session(
                ScreenHarness.Today.AddDays(-(index % ReportsViewModel.ExtendedRangeDays)),
                new DateTimeOffset(2026, 11, 17, 10, 0, 0, TimeSpan.Zero).AddHours(-index)))
            .ToList();

        var viewModel = harness.Reports();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        await viewModel.SetRangeDaysAsync(ReportsViewModel.ExtendedRangeDays);
        sw.Stop();

        var request = Assert.Single(harness.Api.DailyRequests);
        Assert.Equal(ScreenHarness.Today.AddDays(-30), request.From);
        Assert.Equal(ScreenHarness.Today, request.To);
        Assert.True(viewModel.IsThirtyOneDayRange);
        Assert.Equal("31 ngày gần nhất", viewModel.RangeTitleText);
        Assert.Equal(31, viewModel.Days.Count);
        Assert.Equal(93, viewModel.Sessions.Count);
        // 2 section headers + 31 days + 93 sessions = 126 flat virtualized rows
        Assert.Equal(126, viewModel.ReportItems.Count);
        Assert.IsType<ReportSectionHeaderItem>(viewModel.ReportItems[0]);
        Assert.IsType<ReportDayItem>(viewModel.ReportItems[1]);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Switching_range_while_loading_supersedes_inflight_load_and_cached_fallback_filters_to_range()
    {
        var harness = new ScreenHarness();
        var sevenDayStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Api.DailyHandler = async (from, to, ct) =>
        {
            if (to.DayNumber - from.DayNumber + 1 == ReportsViewModel.RangeDays)
            {
                sevenDayStarted.TrySetResult();
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
            }

            return [TestSummaries.Daily(ScreenHarness.Today.AddDays(-20), studySeconds: 2400)];
        };

        var viewModel = harness.Reports();
        var initialLoad = viewModel.LoadAsync();
        await sevenDayStarted.Task;

        await viewModel.SetRangeDaysAsync(ReportsViewModel.ExtendedRangeDays);
        await initialLoad;

        Assert.True(viewModel.IsThirtyOneDayRange);
        Assert.Single(viewModel.Days);
        Assert.Equal(ScreenHarness.Today.AddDays(-20), viewModel.Days[0].Date);

        // Offline fallback in 7-day range must filter out cached days older than 7 days.
        harness.Cache.SaveDaily([
            TestSummaries.Daily(ScreenHarness.Today, studySeconds: 1800),
            TestSummaries.Daily(ScreenHarness.Today.AddDays(-20), studySeconds: 2400),
        ]);
        harness.Api.DailyHandler = null;
        harness.Api.DailyError = new HttpRequestException("offline");

        await viewModel.SetRangeDaysAsync(ReportsViewModel.RangeDays);
        Assert.True(viewModel.IsShowingCachedData);
        Assert.Single(viewModel.Days);
        Assert.Equal(ScreenHarness.Today, viewModel.Days[0].Date);
    }

    [Fact]
    public async Task Offline_7_and_31_day_range_switching_survives_overview_merge_and_computes_accurate_totals()
    {
        var harness = new ScreenHarness();
        var thirtyOneDays = Enumerable.Range(0, ReportsViewModel.ExtendedRangeDays)
            .Select(offset => TestSummaries.Daily(
                ScreenHarness.Today.AddDays(-offset),
                studySeconds: offset < ReportsViewModel.RangeDays ? 3600 : 1800))
            .ToList();

        harness.Api.DailyHandler = (from, to, _) =>
        {
            IReadOnlyList<EduFocus.Cloud.Contracts.Reports.DailySummaryDto> slice = thirtyOneDays
                .Where(d => d.LocalDate >= from && d.LocalDate <= to)
                .ToList();
            return Task.FromResult(slice);
        };

        var reports = harness.Reports();
        await reports.SetRangeDaysAsync(ReportsViewModel.ExtendedRangeDays);
        Assert.Equal(31, reports.Days.Count);
        // 7 * 1h + 24 * 0.5h = 19h
        Assert.Equal("19 giờ", reports.TotalStudyText);

        // Overview loads only today and merges into the shared ParentDataCache;
        // this must NOT prune days 15..31 out of the cache (#175).
        var overview = harness.Overview();
        await overview.LoadAsync();

        // Go completely offline.
        harness.Api.DailyHandler = null;
        harness.Api.DailyError = new HttpRequestException("offline");
        harness.Api.SessionReportListError = new HttpRequestException("offline");

        // Refresh 31-day reports while offline: all 31 cached days must remain intact.
        reports.IsRefreshing = true;
        await reports.RefreshCommand.ExecuteAsync(null);
        Assert.True(reports.IsShowingCachedData);
        Assert.Equal(31, reports.Days.Count);
        Assert.Equal(31, reports.ChartBars.Count);
        Assert.Equal("19 giờ", reports.TotalStudyText);

        // Select an older day (-25) before switching offline 31 -> 7 days.
        reports.SelectCommand.Execute(reports.Days.Single(d => d.Date == ScreenHarness.Today.AddDays(-25)));
        await reports.SelectSevenDaysCommand.ExecuteAsync(null);

        Assert.True(reports.IsSevenDayRange);
        Assert.True(reports.IsShowingCachedData);
        Assert.Equal("7 ngày gần nhất", reports.RangeTitleText);
        Assert.Equal(7, reports.Days.Count);
        Assert.Equal(7, reports.ChartBars.Count);
        Assert.Equal("7 giờ", reports.TotalStudyText);
        Assert.Equal("1 giờ", reports.AverageStudyText);
        Assert.Contains("17/11", reports.SelectedDateText);

        // Switch back offline 7 -> 31 days: all 31 days must reappear with 31-day totals.
        await reports.SelectThirtyOneDaysCommand.ExecuteAsync(null);
        Assert.True(reports.IsThirtyOneDayRange);
        Assert.True(reports.IsShowingCachedData);
        Assert.Equal(31, reports.Days.Count);
        Assert.Equal(31, reports.ChartBars.Count);
        Assert.Equal("19 giờ", reports.TotalStudyText);
    }

    [Fact]
    public async Task Apply_clamps_out_of_range_days_and_sessions_to_selected_window()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyResult =
        [
            TestSummaries.Daily(ScreenHarness.Today, studySeconds: 3600),
            TestSummaries.Daily(ScreenHarness.Today.AddDays(-12), studySeconds: 7200),
        ];
        harness.Api.SessionReportSummaries =
        [
            TestSummaries.Session(ScreenHarness.Today),
            TestSummaries.Session(ScreenHarness.Today.AddDays(-12)),
        ];

        var viewModel = harness.Reports();
        await viewModel.LoadAsync();

        Assert.Single(viewModel.Days);
        Assert.Single(viewModel.ChartBars);
        Assert.Equal("1 giờ", viewModel.TotalStudyText);
        Assert.Equal("1 giờ", viewModel.AverageStudyText);
        Assert.Single(viewModel.Sessions);
    }

    [Fact]
    public async Task Rapid_range_toggling_during_refresh_and_inflight_load_never_throws_disposed_cts_and_clears_refresh_spinner()
    {
        var harness = new ScreenHarness();
        var refreshStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Exception? observedTokenError = null;

        harness.Api.DailyHandler = async (from, to, ct) =>
        {
            var span = to.DayNumber - from.DayNumber + 1;
            if (span == ReportsViewModel.RangeDays && !refreshStarted.Task.IsCompleted)
            {
                refreshStarted.TrySetResult();
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), ct);
                }
                catch (OperationCanceledException)
                {
                    try
                    {
                        _ = ct.WaitHandle;
                    }
                    catch (Exception ex)
                    {
                        observedTokenError = ex;
                    }

                    throw;
                }
            }

            return [TestSummaries.Daily(ScreenHarness.Today.AddDays(-18), studySeconds: 3600)];
        };

        var viewModel = harness.Reports();
        viewModel.IsRefreshing = true;
        var refreshTask = viewModel.RefreshCommand.ExecuteAsync(null);
        await refreshStarted.Task;

        // Switching to 31 days while pull-to-refresh is in-flight must clear IsRefreshing and load 31 days.
        await viewModel.SelectThirtyOneDaysCommand.ExecuteAsync(null);
        await refreshTask;

        Assert.Null(observedTokenError);
        Assert.False(viewModel.IsRefreshing);
        Assert.False(viewModel.IsLoading);
        Assert.True(viewModel.IsThirtyOneDayRange);
        Assert.Single(viewModel.Days);
        Assert.Equal(ScreenHarness.Today.AddDays(-18), viewModel.Days[0].Date);
    }

    [Fact]
    public async Task Exposes_yawn_gaze_and_drowsy_metrics_on_selected_day_and_session_rows()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyResult =
        [
            new EduFocus.Cloud.Contracts.Reports.DailySummaryDto(
                ScreenHarness.Today,
                "Asia/Ho_Chi_Minh",
                TestSummaries.GeneratedAt,
                2,
                7200,
                6000,
                300,
                1200,
                6000,
                5800,
                4800,
                600,
                200,
                180,
                1,
                82.8,
                96.7,
                YawnCount: 4,
                GazeDistractedSeconds: 240),
        ];
        harness.Api.SessionReportSummaries =
        [
            new EduFocus.Cloud.Contracts.Reports.SessionReportSummaryDto(
                Guid.NewGuid(),
                Guid.NewGuid(),
                ScreenHarness.Today,
                new DateTimeOffset(2026, 11, 17, 2, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 11, 17, 2, 45, 0, TimeSpan.Zero),
                EduFocus.Cloud.Contracts.Sync.SessionReportStatus.Completed,
                EduFocus.Cloud.Contracts.Sync.SessionReportTrigger.Manual,
                2700,
                1,
                1,
                false,
                false,
                new[] { "Code.exe" },
                new[] { "khanacademy.org" },
                YawnCount: 3,
                DrowsySeconds: 120,
                GazeDistractedSeconds: 180),
        ];

        var viewModel = harness.Reports();
        await viewModel.LoadAsync();

        Assert.True(viewModel.SelectedHasFatigueMetrics);
        Assert.Equal("4 lần", viewModel.SelectedYawnText);
        Assert.Equal("4 phút", viewModel.SelectedGazeDistractedText);
        Assert.Equal("3 phút", viewModel.SelectedDrowsyText);
        Assert.Contains("Ngáp 4 lần", viewModel.Days[0].FatigueSummaryText);

        var sessionRow = Assert.Single(viewModel.Sessions);
        Assert.True(sessionRow.HasAttentionBadges);
        Assert.Contains("Ngáp 3 lần", sessionRow.AttentionBadgesText);
        Assert.Contains("Liếc mắt 3 phút", sessionRow.AttentionBadgesText);
        Assert.Contains("Mỏi mắt 2 phút", sessionRow.AttentionBadgesText);
    }
}
