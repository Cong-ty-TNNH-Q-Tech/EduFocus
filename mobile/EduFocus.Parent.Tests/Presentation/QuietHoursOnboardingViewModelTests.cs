using EduFocus.Cloud.Contracts.Preferences;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Tests.TestSupport;

namespace EduFocus.Parent.Tests.Presentation;

public sealed class QuietHoursOnboardingViewModelTests
{
    private static readonly TimeZoneInfo HoChiMinhZone = TimeZoneInfo.CreateCustomTimeZone(
        "Asia/Ho_Chi_Minh",
        TimeSpan.FromHours(7),
        "Indochina Time",
        "ICT");

    [Fact]
    public void Defaults_to_22_00_until_06_00_overnight_with_gmt_offset_note()
    {
        var harness = new ScreenHarness();
        var viewModel = harness.QuietHoursOnboarding(HoChiMinhZone);

        Assert.Equal(TimeSpan.FromHours(22), viewModel.QuietStart);
        Assert.Equal(TimeSpan.FromHours(6), viewModel.QuietEnd);
        Assert.True(viewModel.IsOvernight);
        Assert.Equal(480, viewModel.DurationMinutes);
        Assert.Equal("Thời lượng: 8 giờ (qua đêm)", viewModel.DurationText);
        Assert.Equal("Theo múi giờ điện thoại (GMT+7)", viewModel.TimeZoneNoteText);
        Assert.True(viewModel.IsPreset22To06Selected);
        Assert.False(viewModel.IsPreset21To07Selected);
        Assert.False(viewModel.IsCustomPresetSelected);

        Assert.Equal("GMT-5", QuietHoursOnboardingViewModel.FormatGmtOffset(TimeSpan.FromHours(-5)));
        Assert.Equal("GMT+5:30", QuietHoursOnboardingViewModel.FormatGmtOffset(new TimeSpan(5, 30, 0)));
    }

    [Fact]
    public async Task Initialize_prefills_saved_server_hours_and_save_preserves_other_preferences()
    {
        var harness = new ScreenHarness();
        harness.Api.PreferencesResult = new NotificationPreferencesDto(
            AttentionAlert: false,
            DailySummary: false,
            ProtectionOff: true,
            SecurityAlert: true,
            QuietStartMinutes: 21 * 60 + 30,
            QuietEndMinutes: 6 * 60 + 30,
            DailySummaryMinutes: 19 * 60 + 15,
            TimeZoneId: "UTC",
            SecurityAlertBypassQuietHours: false,
            BlockedAttempt: false,
            ActivityAlert: true,
            SessionActivityReport: false);

        var viewModel = harness.QuietHoursOnboarding(HoChiMinhZone);
        var completed = 0;
        viewModel.Completed += (_, _) => completed++;

        await viewModel.InitializeAsync();

        Assert.Equal(new TimeSpan(21, 30, 0), viewModel.QuietStart);
        Assert.Equal(new TimeSpan(6, 30, 0), viewModel.QuietEnd);
        Assert.True(viewModel.IsCustomPresetSelected);
        Assert.Equal("Thời lượng: 9 giờ (qua đêm)", viewModel.DurationText);

        // Apply 21:00–07:00 preset chip and save.
        viewModel.SelectPreset21To07Command.Execute(null);
        Assert.True(viewModel.IsPreset21To07Selected);
        Assert.Equal("Thời lượng: 10 giờ (qua đêm)", viewModel.DurationText);

        await viewModel.SaveAndContinueCommand.ExecuteAsync(null);

        Assert.Equal(1, completed);
        Assert.True(harness.Settings.QuietHoursOnboardingDone);
        var sent = Assert.Single(harness.Api.PreferenceUpdates);
        Assert.Equal(21 * 60, sent.QuietStartMinutes);
        Assert.Equal(7 * 60, sent.QuietEndMinutes);
        Assert.Equal("Asia/Ho_Chi_Minh", sent.TimeZoneId);

        // All non-quiet-hour preferences from the server must remain intact.
        Assert.False(sent.AttentionAlert);
        Assert.False(sent.DailySummary);
        Assert.True(sent.ProtectionOff);
        Assert.True(sent.SecurityAlert);
        Assert.Equal(19 * 60 + 15, sent.DailySummaryMinutes);
        Assert.False(sent.SecurityAlertBypassQuietHours);
        Assert.False(sent.BlockedAttempt);
        Assert.True(sent.ActivityAlert);
        Assert.False(sent.SessionActivityReport);
    }

    [Fact]
    public async Task Offline_prefill_error_falls_back_to_safe_defaults()
    {
        var harness = new ScreenHarness();
        harness.Api.PreferencesError = new HttpRequestException("offline");

        var viewModel = harness.QuietHoursOnboarding(HoChiMinhZone);
        await viewModel.InitializeAsync();

        Assert.Equal(TimeSpan.FromHours(22), viewModel.QuietStart);
        Assert.Equal(TimeSpan.FromHours(6), viewModel.QuietEnd);
        Assert.False(viewModel.HasSaveFailed);
        Assert.False(viewModel.HasValidationError);
    }

    [Fact]
    public async Task Equal_start_and_end_time_shows_validation_error_and_blocks_save()
    {
        var harness = new ScreenHarness();
        var viewModel = harness.QuietHoursOnboarding(HoChiMinhZone);
        var completed = 0;
        viewModel.Completed += (_, _) => completed++;

        viewModel.QuietStart = new TimeSpan(22, 0, 0);
        viewModel.QuietEnd = new TimeSpan(22, 0, 0);

        Assert.False(viewModel.IsTimeRangeValid);
        Assert.True(viewModel.HasValidationError);
        Assert.Equal(QuietHoursOnboardingViewModel.EqualStartEndValidationMessage, viewModel.ValidationMessage);

        await viewModel.SaveAndContinueCommand.ExecuteAsync(null);

        Assert.Empty(harness.Api.PreferenceUpdates);
        Assert.Equal(0, completed);
        Assert.False(harness.Settings.QuietHoursOnboardingDone);
    }

    [Fact]
    public void Skip_marks_onboarding_done_without_calling_cloud()
    {
        var harness = new ScreenHarness();
        var viewModel = harness.QuietHoursOnboarding(HoChiMinhZone);
        var completed = 0;
        viewModel.Completed += (_, _) => completed++;

        viewModel.SkipCommand.Execute(null);

        Assert.Empty(harness.Api.PreferenceUpdates);
        Assert.True(harness.Settings.QuietHoursOnboardingDone);
        Assert.Equal(1, completed);

        // Unlinking resets the flag so the next pairing prompts onboarding again.
        harness.Settings.ClearLink();
        Assert.False(harness.Settings.QuietHoursOnboardingDone);
    }

    [Fact]
    public async Task Save_network_failure_is_non_blocking_allowing_retry_or_continue_anyway()
    {
        var harness = new ScreenHarness();
        harness.Api.UpdatePreferencesError = new HttpRequestException("offline");
        var viewModel = harness.QuietHoursOnboarding(HoChiMinhZone);
        var completed = 0;
        viewModel.Completed += (_, _) => completed++;

        await viewModel.SaveAndContinueCommand.ExecuteAsync(null);

        Assert.True(viewModel.HasSaveFailed);
        Assert.Equal(QuietHoursOnboardingViewModel.SaveFailureInlineMessage, viewModel.SaveErrorMessage);
        Assert.Equal(0, completed);
        Assert.False(harness.Settings.QuietHoursOnboardingDone);

        // Parent can choose "Tiếp tục" immediately without being trapped by offline network.
        viewModel.ContinueAnywayCommand.Execute(null);

        Assert.True(harness.Settings.QuietHoursOnboardingDone);
        Assert.Equal(1, completed);
        Assert.Single(harness.Api.PreferenceUpdates);
    }

    [Fact]
    public async Task Unauthorized_during_save_triggers_session_expiry_without_marking_done()
    {
        var harness = new ScreenHarness();
        harness.Api.UpdatePreferencesError = new CloudApiException(401, "invalid_token", "Expired");
        var expired = 0;
        harness.Session.Expired += () => expired++;

        var viewModel = harness.QuietHoursOnboarding(HoChiMinhZone);
        var completed = 0;
        viewModel.Completed += (_, _) => completed++;

        await viewModel.SaveAndContinueCommand.ExecuteAsync(null);

        Assert.Equal(1, expired);
        Assert.Equal(0, completed);
        Assert.False(harness.State.IsLinked);
        Assert.False(harness.Settings.QuietHoursOnboardingDone);
    }
}
