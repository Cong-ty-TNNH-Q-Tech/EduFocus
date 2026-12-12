using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Tests.TestSupport;

namespace EduFocus.Parent.Tests.Presentation;

public sealed class NotificationPreferencesViewModelTests
{
    [Fact]
    public async Task Loads_preferences_without_fetching_notification_history()
    {
        var harness = new ScreenHarness();
        harness.Api.PreferencesResult = new(
            true, false, true, true, 21 * 60, 6 * 60, 20 * 60, "Asia/Ho_Chi_Minh");

        var viewModel = harness.NotificationPreferences();
        await viewModel.LoadAsync();

        Assert.Empty(harness.Api.NotificationRequests);
        Assert.True(viewModel.CanEditPreferences);
        Assert.True(viewModel.AttentionAlert);
        Assert.False(viewModel.DailySummary);
        Assert.Equal(TimeSpan.FromHours(21), viewModel.QuietStart);
        Assert.Equal(TimeSpan.FromHours(6), viewModel.QuietEnd);
        Assert.Equal(TimeSpan.FromHours(20), viewModel.DailySummaryTime);
        Assert.Equal("Thời lượng: 9 giờ (qua đêm)", viewModel.QuietHoursDurationText);
    }

    [Fact]
    public async Task Save_preferences_puts_all_toggles_and_preserves_security_alert_bypass_quiet_hours()
    {
        var harness = new ScreenHarness();
        harness.Api.PreferencesResult = new(
            true,
            true,
            true,
            true,
            22 * 60,
            6 * 60,
            20 * 60 + 30,
            "Asia/Ho_Chi_Minh",
            SecurityAlertBypassQuietHours: false);

        var viewModel = harness.NotificationPreferences();
        await viewModel.LoadAsync();

        viewModel.DailySummary = false;
        viewModel.BlockedAttempt = false;
        viewModel.ActivityAlert = false;
        viewModel.SessionActivityReport = false;
        viewModel.QuietStart = new TimeSpan(21, 15, 0);
        viewModel.DailySummaryTime = new TimeSpan(19, 45, 0);

        await viewModel.SavePreferencesCommand.ExecuteAsync(null);

        var request = Assert.Single(harness.Api.PreferenceUpdates);
        Assert.True(request.AttentionAlert);
        Assert.False(request.DailySummary);
        Assert.False(request.BlockedAttempt);
        Assert.False(request.ActivityAlert);
        Assert.False(request.SessionActivityReport);
        Assert.False(request.SecurityAlertBypassQuietHours);
        Assert.Equal(21 * 60 + 15, request.QuietStartMinutes);
        Assert.Equal(6 * 60, request.QuietEndMinutes);
        Assert.Equal(19 * 60 + 45, request.DailySummaryMinutes);
        Assert.Equal("Asia/Ho_Chi_Minh", request.TimeZoneId);
        Assert.Equal("Đã lưu tùy chọn thông báo.", viewModel.PreferencesStatus);
        Assert.False(viewModel.PreferencesStatusIsError);
        Assert.False(viewModel.IsSavingPreferences);
    }

    [Fact]
    public async Task Equal_quiet_start_and_end_is_rejected_before_calling_cloud()
    {
        var harness = new ScreenHarness();
        var viewModel = harness.NotificationPreferences();
        await viewModel.LoadAsync();

        viewModel.QuietStart = TimeSpan.FromHours(22);
        viewModel.QuietEnd = TimeSpan.FromHours(22);
        await viewModel.SavePreferencesCommand.ExecuteAsync(null);

        Assert.Empty(harness.Api.PreferenceUpdates);
        Assert.True(viewModel.PreferencesStatusIsError);
        Assert.Equal(NotificationPreferencesViewModel.EqualQuietHoursMessage, viewModel.PreferencesStatus);
    }

    [Fact]
    public async Task Save_failure_shows_friendly_error()
    {
        var harness = new ScreenHarness();
        var viewModel = harness.NotificationPreferences();
        await viewModel.LoadAsync();
        harness.Api.UpdatePreferencesError = new HttpRequestException("offline");

        await viewModel.SavePreferencesCommand.ExecuteAsync(null);

        Assert.True(viewModel.PreferencesStatusIsError);
        Assert.Contains("Không lưu được tùy chọn", viewModel.PreferencesStatus);
    }

    [Fact]
    public async Task Background_load_preserves_unsaved_edits_until_explicit_refresh()
    {
        var harness = new ScreenHarness();
        var viewModel = harness.NotificationPreferences();
        await viewModel.LoadAsync();

        viewModel.DailySummary = false;
        await viewModel.LoadAsync();
        Assert.False(viewModel.DailySummary);

        viewModel.IsRefreshing = true;
        await viewModel.RefreshCommand.ExecuteAsync(null);
        Assert.True(viewModel.DailySummary);
    }

    [Fact]
    public async Task Unlinked_and_unauthorized_states_disable_preference_editing()
    {
        var harness = new ScreenHarness();
        var viewModel = harness.NotificationPreferences();
        await viewModel.LoadAsync();
        Assert.True(viewModel.CanEditPreferences);

        harness.State.IsLinked = false;
        await viewModel.LoadAsync();
        Assert.False(viewModel.CanEditPreferences);

        var secondHarness = new ScreenHarness();
        secondHarness.Api.PreferencesError = new CloudApiException(401, "invalid_token", "Expired");
        var expired = 0;
        secondHarness.Session.Expired += () => expired++;

        var secondVm = secondHarness.NotificationPreferences();
        await secondVm.LoadAsync();

        Assert.Equal(1, expired);
        Assert.False(secondHarness.State.IsLinked);
        Assert.False(secondVm.CanEditPreferences);
        Assert.Equal(CloudErrors.SessionExpired, secondVm.PreferencesStatus);
    }
}
