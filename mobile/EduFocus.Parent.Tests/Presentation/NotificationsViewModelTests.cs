using EduFocus.Cloud.Contracts.Notifications;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Tests.TestSupport;

namespace EduFocus.Parent.Tests.Presentation;

public sealed class NotificationsViewModelTests
{
    [Fact]
    public async Task Loads_first_page_without_fetching_preferences_and_marks_items_seen()
    {
        var harness = new ScreenHarness();
        var createdAt = new DateTimeOffset(2026, 11, 17, 10, 30, 0, TimeSpan.Zero);
        harness.Api.NotificationPages.Add(new NotificationListResponse(
            [TestNotifications.Notification(createdAt: createdAt)],
            "cursor-1"));

        var viewModel = harness.Notifications();
        await viewModel.LoadAsync();

        var request = Assert.Single(harness.Api.NotificationRequests);
        Assert.Equal(50, request.Limit);
        Assert.Null(request.Before);

        var item = Assert.Single(viewModel.Items);
        Assert.Equal("Tổng kết ngày", item.CategoryText);
        Assert.Equal("17:30 17/11/2026", item.TimeText);
        Assert.Equal("Đã gửi", item.StatusText);
        Assert.True(viewModel.HasItems);
        Assert.False(viewModel.ShowEmptyState);
        Assert.True(viewModel.CanLoadMore);
        Assert.Equal(createdAt, harness.Settings.NotificationsLastSeenUtc);
        Assert.Equal(0, harness.Badge.UnreadCount);
    }

    [Fact]
    public async Task Load_more_appends_pages_with_cursor()
    {
        var harness = new ScreenHarness();
        harness.Api.NotificationPages.Add(new NotificationListResponse(
            [TestNotifications.Notification()],
            "cursor-1"));
        harness.Api.NotificationPages.Add(new NotificationListResponse(
            [TestNotifications.Notification(NotificationKind.SecurityAlert)],
            null));

        var viewModel = harness.Notifications();
        await viewModel.LoadAsync();
        await viewModel.LoadMoreCommand.ExecuteAsync(null);

        Assert.Equal(2, harness.Api.NotificationRequests.Count);
        Assert.Equal("cursor-1", harness.Api.NotificationRequests[1].Before);
        Assert.Equal(2, viewModel.Items.Count);
        Assert.False(viewModel.CanLoadMore);
        Assert.False(viewModel.IsLoadingMore);
    }

    [Fact]
    public async Task Activity_and_session_report_notifications_expose_report_links()
    {
        var harness = new ScreenHarness();
        var referenceId = Guid.NewGuid();
        harness.Api.NotificationPages.Add(new NotificationListResponse(
            [
                TestNotifications.Notification(NotificationKind.ActivityAlert),
                TestNotifications.Notification(
                    NotificationKind.SessionActivityReport,
                    referenceId: referenceId)
            ],
            null));

        var viewModel = harness.Notifications();
        await viewModel.LoadAsync();

        Assert.Equal(2, viewModel.Items.Count);
        Assert.Equal("Hoạt động trong phiên học", viewModel.Items[0].CategoryText);
        Assert.False(viewModel.Items[0].CanOpenReport);
        Assert.Equal("Báo cáo phiên học", viewModel.Items[1].CategoryText);
        Assert.True(viewModel.Items[1].CanOpenReport);
        Assert.Equal(referenceId, viewModel.Items[1].ReferenceId);
    }

    [Fact]
    public async Task Error_falls_back_to_cached_notifications()
    {
        var harness = new ScreenHarness();
        harness.Cache.SaveNotifications(new NotificationListResponse(
            [TestNotifications.Notification(NotificationKind.AttentionAlert)],
            null));
        harness.Api.NotificationsError = new HttpRequestException("offline");

        var viewModel = harness.Notifications();
        await viewModel.LoadAsync();

        Assert.True(viewModel.HasError);
        Assert.True(viewModel.IsShowingCachedData);
        Assert.True(viewModel.HasItems);
        Assert.Equal("Cảnh báo tập trung", Assert.Single(viewModel.Items).CategoryText);
        Assert.NotEmpty(viewModel.CachedBannerText);
    }

    [Fact]
    public async Task Empty_history_shows_empty_state()
    {
        var harness = new ScreenHarness();

        var viewModel = harness.Notifications();
        await viewModel.LoadAsync();

        Assert.False(viewModel.HasItems);
        Assert.True(viewModel.ShowEmptyState);
        Assert.False(viewModel.CanLoadMore);
    }

    [Fact]
    public async Task Unauthorized_signals_session_expiry()
    {
        var harness = new ScreenHarness();
        harness.Api.NotificationsError = new CloudApiException(401, "invalid_token", "Hết phiên.");
        var raised = 0;
        harness.Session.Expired += () => raised++;

        var viewModel = harness.Notifications();
        await viewModel.LoadAsync();

        Assert.Equal(1, raised);
        Assert.False(harness.State.IsLinked);
        Assert.Equal(Core.Presentation.CloudErrors.SessionExpired, viewModel.ErrorMessage);
    }

    [Fact]
    public async Task Unlinked_state_clears_items_and_badge()
    {
        var harness = new ScreenHarness();
        harness.Api.NotificationPages.Add(new NotificationListResponse(
            [TestNotifications.Notification()],
            null));
        var viewModel = harness.Notifications();
        await viewModel.LoadAsync();
        Assert.Single(viewModel.Items);

        harness.State.IsLinked = false;
        await viewModel.LoadAsync();

        Assert.Empty(viewModel.Items);
        Assert.Equal(0, harness.Badge.UnreadCount);
    }

    [Fact]
    public async Task Load_more_is_skipped_while_loading_or_refreshing()
    {
        var harness = new ScreenHarness();
        harness.Api.NotificationPages.Add(new NotificationListResponse(
            [TestNotifications.Notification()],
            "cursor-1"));
        var viewModel = harness.Notifications();
        await viewModel.LoadAsync();

        viewModel.IsRefreshing = true;
        await viewModel.LoadMoreCommand.ExecuteAsync(null);
        viewModel.IsRefreshing = false;

        Assert.Single(harness.Api.NotificationRequests);
    }

    [Fact]
    public async Task Pull_to_refresh_runs_when_refresh_view_already_set_flag()
    {
        var harness = new ScreenHarness();
        harness.Api.NotificationPages.Add(new NotificationListResponse(
            [TestNotifications.Notification()],
            null));

        var viewModel = harness.Notifications();
        viewModel.IsRefreshing = true;
        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.Single(harness.Api.NotificationRequests);
        Assert.False(viewModel.IsRefreshing);
        Assert.False(viewModel.HasError);
    }

    [Fact]
    public async Task LoadMore_superseded_by_reload_or_family_switch_discards_stale_page_and_errors()
    {
        var harness = new ScreenHarness();
        var page2Entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowPage2Finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var firstItem = TestNotifications.Notification(NotificationKind.DailySummary);
        var stalePage2Item = TestNotifications.Notification(NotificationKind.SecurityAlert);
        var freshReloadItem = TestNotifications.Notification(NotificationKind.AttentionAlert);

        var callIndex = 0;
        harness.Api.NotificationsHandler = async (_, before, ct) =>
        {
            var current = Interlocked.Increment(ref callIndex);
            if (current == 1)
            {
                return new NotificationListResponse([firstItem], "cursor-a1");
            }

            if (before == "cursor-a1")
            {
                page2Entered.TrySetResult();
                await allowPage2Finish.Task;
                ct.ThrowIfCancellationRequested();
                return new NotificationListResponse([stalePage2Item], "cursor-a2");
            }

            return new NotificationListResponse([freshReloadItem], null);
        };

        var viewModel = harness.Notifications();
        await viewModel.LoadAsync();
        Assert.True(viewModel.CanLoadMore);

        var loadMoreTask = viewModel.LoadMoreCommand.ExecuteAsync(null);
        await page2Entered.Task;

        var reloadTask = viewModel.LoadAsync();
        allowPage2Finish.SetResult();
        await Task.WhenAll(loadMoreTask, reloadTask);

        Assert.False(viewModel.HasError);
        Assert.False(viewModel.IsLoadingMore);
        Assert.False(viewModel.CanLoadMore);
        Assert.Equal(freshReloadItem.Id, Assert.Single(viewModel.Items).Id);

        harness.Api.NotificationsHandler = (_, _, _) =>
            Task.FromResult(new NotificationListResponse([firstItem], "cursor-family-a"));
        await viewModel.LoadAsync();
        Assert.True(viewModel.CanLoadMore);

        var requestsBeforeSwitch = harness.Api.NotificationRequests.Count;
        harness.State.FamilyId = Guid.NewGuid();
        await viewModel.LoadMoreCommand.ExecuteAsync(null);
        Assert.Equal(requestsBeforeSwitch, harness.Api.NotificationRequests.Count);
    }
}
