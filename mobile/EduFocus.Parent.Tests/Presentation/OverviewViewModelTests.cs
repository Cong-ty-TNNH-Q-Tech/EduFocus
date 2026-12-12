using EduFocus.Cloud.Contracts.Notifications;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Tests.TestSupport;

namespace EduFocus.Parent.Tests.Presentation;

public sealed class OverviewViewModelTests
{
    [Fact]
    public async Task Loads_today_summary_and_formats_values()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyResult = [TestSummaries.Daily(ScreenHarness.Today)];

        var viewModel = harness.Overview();
        await viewModel.LoadAsync();

        Assert.Equal((ScreenHarness.Today, ScreenHarness.Today), Assert.Single(harness.Api.DailyRequests));
        Assert.True(viewModel.HasSummary);
        Assert.False(viewModel.ShowEmptyState);
        Assert.False(viewModel.HasError);
        Assert.Equal("2 giờ 15 phút", viewModel.StudyTimeText);
        Assert.Equal("2 giờ 30 phút", viewModel.ActiveTimeText);
        Assert.Equal("30 phút", viewModel.OnlineClassTimeText);
        Assert.Equal("3", viewModel.SessionsText);
        Assert.Equal("2", viewModel.BlockedText);
        Assert.Equal("82,5%", viewModel.AttentionText);
        Assert.Equal("96,0%", viewModel.CoverageText);
        Assert.Equal(0.825, viewModel.AttentionPercentValue, 6);
        Assert.Equal(0.96, viewModel.CoveragePercentValue, 6);
        Assert.Equal("Chào buổi sáng", viewModel.GreetingText);
        Assert.False(viewModel.ShowCoverageWarning);
        Assert.Equal("Cập nhật lúc 17:30 17/11/2026", viewModel.LastUpdatedText);
        Assert.StartsWith("Hôm nay, Thứ Ba", viewModel.TodayText);
        Assert.False(viewModel.IsShowingCachedData);
    }

    [Fact]
    public async Task Null_attention_and_coverage_show_a_dash()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyResult = [TestSummaries.Daily(ScreenHarness.Today, attention: null, coverage: null)];

        var viewModel = harness.Overview();
        await viewModel.LoadAsync();

        Assert.Equal("—", viewModel.AttentionText);
        Assert.Equal("—", viewModel.CoverageText);
        Assert.Equal(0, viewModel.AttentionPercentValue);
        Assert.Equal(0, viewModel.CoveragePercentValue);
        Assert.False(viewModel.ShowCoverageWarning);
    }

    [Fact]
    public async Task Low_coverage_shows_warning()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyResult = [TestSummaries.Daily(ScreenHarness.Today, coverage: 42.4)];

        var viewModel = harness.Overview();
        await viewModel.LoadAsync();

        Assert.True(viewModel.ShowCoverageWarning);
        Assert.Equal("42,4%", viewModel.CoverageText);
    }

    [Fact]
    public async Task Empty_response_shows_empty_state()
    {
        var harness = new ScreenHarness();

        var viewModel = harness.Overview();
        await viewModel.LoadAsync();

        Assert.False(viewModel.HasSummary);
        Assert.True(viewModel.ShowEmptyState);
        Assert.Equal("—", viewModel.StudyTimeText);
    }

    [Fact]
    public async Task Network_error_falls_back_to_cached_today()
    {
        var harness = new ScreenHarness();
        harness.Cache.SaveDaily([TestSummaries.Daily(ScreenHarness.Today, studySeconds: 5400)]);
        harness.Api.DailyError = new HttpRequestException("offline");

        var viewModel = harness.Overview();
        await viewModel.LoadAsync();

        Assert.True(viewModel.HasError);
        Assert.True(viewModel.IsShowingCachedData);
        Assert.True(viewModel.HasSummary);
        Assert.Equal("1 giờ 30 phút", viewModel.StudyTimeText);
        Assert.Contains("10:00 17/11/2026", viewModel.CachedBannerText);
    }

    [Fact]
    public async Task Loading_today_preserves_earlier_cached_days()
    {
        var harness = new ScreenHarness();
        var yesterday = ScreenHarness.Today.AddDays(-1);
        harness.Cache.SaveDaily(
        [
            TestSummaries.Daily(yesterday, studySeconds: 3600),
            TestSummaries.Daily(ScreenHarness.Today, studySeconds: 1200),
        ]);
        harness.Api.DailyResult = [TestSummaries.Daily(ScreenHarness.Today, studySeconds: 2400)];

        var viewModel = harness.Overview();
        await viewModel.LoadAsync();

        Assert.True(harness.Cache.TryGetDaily(out var cached, out _));
        Assert.Equal(2, cached.Count);
        Assert.Equal(3600, cached.Single(d => d.LocalDate == yesterday).StudySeconds);
        Assert.Equal(2400, cached.Single(d => d.LocalDate == ScreenHarness.Today).StudySeconds);
    }

    [Fact]
    public async Task Unauthorized_clears_the_link_and_raises_expiry()
    {
        var harness = new ScreenHarness();
        harness.Cache.SaveDaily([TestSummaries.Daily(ScreenHarness.Today)]);
        harness.Api.DailyError = new CloudApiException(401, "invalid_token", "Mã truy cập không hợp lệ.");
        var raised = 0;
        harness.Session.Expired += () => raised++;

        var viewModel = harness.Overview();
        await viewModel.LoadAsync();

        Assert.Equal(1, raised);
        Assert.False(harness.State.IsLinked);
        Assert.Null(harness.Tokens.Token);
        Assert.Null(harness.Settings.FamilyId);
        Assert.False(harness.Cache.TryGetDaily(out _, out _));
        Assert.Equal(CloudErrors.SessionExpired, viewModel.ErrorMessage);
    }

    [Fact]
    public async Task Unlinked_device_does_not_call_the_cloud()
    {
        var harness = new ScreenHarness();
        harness.State.IsLinked = false;

        var viewModel = harness.Overview();
        await viewModel.LoadAsync();

        Assert.Empty(harness.Api.DailyRequests);
        Assert.Empty(harness.Api.NotificationRequests);
        Assert.True(viewModel.ShowEmptyState);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public async Task Refresh_command_reloads_data()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyResult = [TestSummaries.Daily(ScreenHarness.Today)];

        var viewModel = harness.Overview();
        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.Single(harness.Api.DailyRequests);
        Assert.True(viewModel.HasSummary);
        Assert.False(viewModel.IsRefreshing);
    }

    [Fact]
    public async Task Pull_to_refresh_runs_when_refresh_view_already_set_flag()
    {
        var harness = new ScreenHarness();
        harness.Api.DailyResult = [TestSummaries.Daily(ScreenHarness.Today)];

        var viewModel = harness.Overview();
        viewModel.IsRefreshing = true;
        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.Single(harness.Api.DailyRequests);
        Assert.True(viewModel.HasSummary);
        Assert.False(viewModel.IsRefreshing);
    }

    [Fact]
    public async Task Unread_bell_badge_counts_unseen_items_and_clears_when_notification_center_is_opened()
    {
        var harness = new ScreenHarness();
        var t1 = new DateTimeOffset(2026, 11, 17, 9, 0, 0, TimeSpan.Zero);
        var t2 = new DateTimeOffset(2026, 11, 17, 10, 0, 0, TimeSpan.Zero);
        var t3 = new DateTimeOffset(2026, 11, 17, 11, 0, 0, TimeSpan.Zero);

        harness.Api.DailyResult = [TestSummaries.Daily(ScreenHarness.Today)];
        harness.Api.NotificationPages.Add(new NotificationListResponse(
            [
                TestNotifications.Notification(NotificationKind.AttentionAlert, createdAt: t2),
                TestNotifications.Notification(NotificationKind.DailySummary, createdAt: t1),
            ],
            null));

        var overview = harness.Overview();
        await overview.LoadAsync();

        Assert.True(overview.HasUnreadNotifications);
        Assert.Equal(2, overview.UnreadNotificationsCount);
        Assert.Equal("2", overview.UnreadNotificationsBadgeText);
        Assert.Contains("2 thông báo chưa xem", overview.NotificationsBellAccessibilityDescription);

        // Opening Notification Center marks page 1 seen and clears Overview's bell badge immediately.
        var notifications = harness.Notifications();
        await notifications.LoadAsync();

        Assert.False(overview.HasUnreadNotifications);
        Assert.Equal(0, overview.UnreadNotificationsCount);
        Assert.Equal(string.Empty, overview.UnreadNotificationsBadgeText);
        Assert.Equal(t2, harness.Settings.NotificationsLastSeenUtc);

        // A newer notification arriving later shows badge "1".
        harness.Api.NotificationPages.Clear();
        harness.Api.NotificationRequests.Clear();
        harness.Api.NotificationPages.Add(new NotificationListResponse(
            [
                TestNotifications.Notification(NotificationKind.SecurityAlert, createdAt: t3),
                TestNotifications.Notification(NotificationKind.AttentionAlert, createdAt: t2),
                TestNotifications.Notification(NotificationKind.DailySummary, createdAt: t1),
            ],
            null));

        await overview.RefreshCommand.ExecuteAsync(null);

        Assert.True(overview.HasUnreadNotifications);
        Assert.Equal(1, overview.UnreadNotificationsCount);
        Assert.Equal("1", overview.UnreadNotificationsBadgeText);
    }

    [Fact]
    public void Overview_does_not_expose_remote_protection_or_live_snapshot_members()
    {
        var members = typeof(OverviewViewModel).GetMembers().Select(m => m.Name).ToHashSet(StringComparer.Ordinal);

        Assert.DoesNotContain("ToggleProtectionCommand", members);
        Assert.DoesNotContain("OpenLiveSnapshotCommand", members);
        Assert.DoesNotContain("LiveSnapshotRequested", members);
        Assert.DoesNotContain("HasProtectionCard", members);
    }
}
