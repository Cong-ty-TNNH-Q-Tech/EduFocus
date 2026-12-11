using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Protection;
using EduFocus.Cloud.Contracts.Sync;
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
        // RefreshView flips IsRefreshing before executing the command; the
        // command must still load and reset the spinner.
        viewModel.IsRefreshing = true;
        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.Single(harness.Api.DailyRequests);
        Assert.True(viewModel.HasSummary);
        Assert.False(viewModel.IsRefreshing);
    }

    [Fact]
    public async Task Protection_card_displays_online_and_offline_thresholds_source_and_schedule_override()
    {
        var harness = new ScreenHarness();
        var desktopId = Guid.NewGuid();
        harness.Api.ProtectionStateResult = new ProtectionStateDto(
            desktopId,
            "PC Học tập",
            HasState: true,
            Enabled: true,
            Source: ProtectionStateSource.Schedule,
            ScheduleOverrideUntilUtc: null,
            LastChangedAtUtc: ScreenHarness.Now.AddMinutes(-15),
            UpdatedAtUtc: ScreenHarness.Now.AddMinutes(-1),
            LastSeenAtUtc: ScreenHarness.Now.AddSeconds(-90),
            ServerTimeUtc: ScreenHarness.Now);

        var viewModel = harness.Overview();
        await viewModel.LoadAsync();

        Assert.True(viewModel.HasProtectionCard);
        Assert.Equal("PC Học tập", viewModel.DesktopDisplayName);
        Assert.True(viewModel.IsProtectionActive);
        Assert.Equal("Đang bật", viewModel.ProtectionStatusText);
        Assert.Equal("Nguồn: Theo lịch", viewModel.ProtectionSourceText);
        Assert.True(viewModel.IsDesktopOnline);
        Assert.Equal("Máy tính đang trực tuyến", viewModel.DesktopPresenceText);
        Assert.Equal("Tắt bảo vệ", viewModel.ToggleButtonText);
        Assert.Equal("Cập nhật lúc 09:45 17/11/2026", viewModel.ProtectionUpdatedText);
        Assert.Contains("PC Học tập: Đang bật", viewModel.ProtectionAccessibilityDescription);

        // Now simulate desktop offline (> 2 minutes) and disabled remotely with a schedule override.
        harness.Api.ProtectionStateResult = new ProtectionStateDto(
            desktopId,
            "PC Học tập",
            HasState: true,
            Enabled: false,
            Source: ProtectionStateSource.Remote,
            ScheduleOverrideUntilUtc: ScreenHarness.Now.AddHours(1),
            LastChangedAtUtc: ScreenHarness.Now.AddMinutes(-10),
            UpdatedAtUtc: ScreenHarness.Now.AddMinutes(-10),
            LastSeenAtUtc: ScreenHarness.Now.AddMinutes(-5),
            ServerTimeUtc: ScreenHarness.Now);

        await viewModel.RefreshCommand.ExecuteAsync(null);

        Assert.True(viewModel.IsProtectionOff);
        Assert.Equal("Đang tắt", viewModel.ProtectionStatusText);
        Assert.Equal("Nguồn: Từ xa (tạm dừng lịch đến 11:00)", viewModel.ProtectionSourceText);
        Assert.False(viewModel.IsDesktopOnline);
        Assert.Equal("Máy tính offline từ 09:55 17/11/2026", viewModel.DesktopPresenceText);
        Assert.Equal("Bật bảo vệ", viewModel.ToggleButtonText);
    }

    [Fact]
    public async Task Disable_protection_requires_biometric_authorization_and_cancel_sends_zero_requests()
    {
        var harness = new ScreenHarness();
        var desktopId = Guid.NewGuid();
        harness.Api.ProtectionStateResult = ActiveProtection(desktopId, enabled: true);

        // 1. User cancels biometric / confirmation -> zero command requests sent.
        harness.ProtectionAuth.AuthorizeDisableResult = false;
        var viewModel = harness.Overview();
        await viewModel.LoadAsync();

        await viewModel.ToggleProtectionCommand.ExecuteAsync(null);

        Assert.Equal(1, harness.ProtectionAuth.AuthorizeDisableCalls);
        Assert.Empty(harness.Api.CreatedCommands);
        Assert.True(viewModel.IsProtectionActive);

        // 2. Missing auth service also fails closed and sends zero command requests.
        var noAuthViewModel = harness.Overview(withProtectionAuth: false);
        await noAuthViewModel.LoadAsync();
        await noAuthViewModel.ToggleProtectionCommand.ExecuteAsync(null);
        Assert.Empty(harness.Api.CreatedCommands);
    }

    [Fact]
    public async Task Toggle_disable_and_enable_poll_every_two_seconds_refresh_state_and_notify_toast()
    {
        var harness = new ScreenHarness();
        var desktopId = Guid.NewGuid();
        var commandId = Guid.NewGuid();
        harness.Api.ProtectionStateResult = ActiveProtection(desktopId, enabled: true);

        var viewModel = harness.Overview();
        await viewModel.LoadAsync();

        harness.Api.CreateCommandResult = new CommandDto(
            commandId,
            desktopId,
            Guid.NewGuid(),
            RemoteCommandKind.DisableProtection,
            RemoteCommandStatus.Pending,
            ScreenHarness.Now,
            ScreenHarness.Now.AddMinutes(5));
        harness.Api.PollCommandSequence.Enqueue(new CommandDto(
            commandId,
            desktopId,
            Guid.NewGuid(),
            RemoteCommandKind.DisableProtection,
            RemoteCommandStatus.Delivered,
            ScreenHarness.Now,
            ScreenHarness.Now.AddMinutes(5),
            DeliveredAtUtc: ScreenHarness.Now.AddSeconds(1)));
        harness.Api.PollCommandSequence.Enqueue(new CommandDto(
            commandId,
            desktopId,
            Guid.NewGuid(),
            RemoteCommandKind.DisableProtection,
            RemoteCommandStatus.Succeeded,
            ScreenHarness.Now,
            ScreenHarness.Now.AddMinutes(5),
            CompletedAtUtc: ScreenHarness.Now.AddSeconds(2),
            ResultCode: "ok"));

        // After command succeeds, server returns updated OFF state.
        harness.Api.ProtectionStateResult = ActiveProtection(
            desktopId,
            enabled: false,
            source: ProtectionStateSource.Remote);

        await viewModel.ToggleProtectionCommand.ExecuteAsync(null);

        Assert.Equal(1, harness.ProtectionAuth.AuthorizeDisableCalls);
        var sent = Assert.Single(harness.Api.CreatedCommands);
        Assert.Equal(RemoteCommandKind.DisableProtection, sent.Kind);
        Assert.Equal(desktopId, sent.TargetDeviceId);
        Assert.Equal(2, harness.Api.PolledCommands.Count);
        Assert.All(harness.Delays, d => Assert.Equal(TimeSpan.FromSeconds(2), d));
        Assert.False(viewModel.IsCommandInFlight);
        Assert.True(viewModel.IsProtectionOff);
        Assert.Equal("Đang tắt", viewModel.ProtectionStatusText);
        Assert.Equal("Đã tắt bảo vệ từ xa.", viewModel.CommandSuccessMessage);
        Assert.Contains("Đã tắt bảo vệ từ xa.", harness.ProtectionAuth.SuccessNotifications);
    }

    [Fact]
    public async Task Offline_timeout_and_engine_failure_show_clear_vietnamese_error_and_retry_reauthenticates()
    {
        var harness = new ScreenHarness();
        var desktopId = Guid.NewGuid();
        var commandId = Guid.NewGuid();
        harness.Api.ProtectionStateResult = new ProtectionStateDto(
            desktopId,
            "PC Học tập",
            HasState: true,
            Enabled: true,
            Source: ProtectionStateSource.Manual,
            ScheduleOverrideUntilUtc: null,
            LastChangedAtUtc: ScreenHarness.Now.AddMinutes(-20),
            UpdatedAtUtc: ScreenHarness.Now.AddMinutes(-20),
            LastSeenAtUtc: ScreenHarness.Now.AddMinutes(-10),
            ServerTimeUtc: ScreenHarness.Now);

        var viewModel = harness.Overview();
        await viewModel.LoadAsync();
        Assert.False(viewModel.IsDesktopOnline);

        // 15 polls all return Pending -> 30s timeout while desktop is offline.
        harness.Api.CreateCommandResult = new CommandDto(
            commandId,
            desktopId,
            Guid.NewGuid(),
            RemoteCommandKind.DisableProtection,
            RemoteCommandStatus.Pending,
            ScreenHarness.Now,
            ScreenHarness.Now.AddMinutes(5));
        for (var i = 0; i < OverviewViewModel.MaxCommandPollAttempts; i++)
        {
            harness.Api.PollCommandSequence.Enqueue(harness.Api.CreateCommandResult);
        }

        await viewModel.ToggleProtectionCommand.ExecuteAsync(null);

        Assert.Equal(OverviewViewModel.MaxCommandPollAttempts, harness.Api.PolledCommands.Count);
        Assert.True(viewModel.IsProtectionActive);
        Assert.False(viewModel.HasCommandSuccess);
        Assert.True(viewModel.CanRetryCommand);
        Assert.Contains("ngoại tuyến", viewModel.CommandErrorMessage);

        // Retrying a disable command still enforces biometric auth and surfaces engine failure clearly.
        var retryCommandId = Guid.NewGuid();
        harness.Api.CreateCommandResult = new CommandDto(
            retryCommandId,
            desktopId,
            Guid.NewGuid(),
            RemoteCommandKind.DisableProtection,
            RemoteCommandStatus.Pending,
            ScreenHarness.Now,
            ScreenHarness.Now.AddMinutes(5));
        harness.Api.PollCommandSequence.Enqueue(new CommandDto(
            retryCommandId,
            desktopId,
            Guid.NewGuid(),
            RemoteCommandKind.DisableProtection,
            RemoteCommandStatus.Failed,
            ScreenHarness.Now,
            ScreenHarness.Now.AddMinutes(5),
            CompletedAtUtc: ScreenHarness.Now.AddSeconds(2),
            ResultCode: "protection_engine_error"));

        await viewModel.RetryProtectionCommand.ExecuteAsync(null);

        Assert.Equal(2, harness.ProtectionAuth.AuthorizeDisableCalls);
        Assert.True(viewModel.CanRetryCommand);
        Assert.Contains("bộ máy bảo vệ", viewModel.CommandErrorMessage);
    }

    [Fact]
    public async Task Conflict_409_rate_limit_429_and_unauthorized_401_are_handled_cleanly()
    {
        var harness = new ScreenHarness();
        var desktopId = Guid.NewGuid();
        harness.Api.ProtectionStateResult = ActiveProtection(desktopId, enabled: false);

        var viewModel = harness.Overview();
        await viewModel.LoadAsync();

        // 409 command_pending
        harness.Api.CreateCommandError = new CloudApiException(
            409,
            "command_pending",
            "Conflict");
        await viewModel.ToggleProtectionCommand.ExecuteAsync(null);
        Assert.Equal("Đang có lệnh chờ trên máy tính.", viewModel.CommandErrorMessage);
        Assert.True(viewModel.CanRetryCommand);

        // 429 Retry-After countdown
        harness.Delays.Clear();
        harness.Api.CreateCommandError = new CloudApiException(
            429,
            "rate_limited",
            "Too Many Requests",
            retryAfter: TimeSpan.FromSeconds(3));
        await viewModel.ToggleProtectionCommand.ExecuteAsync(null);

        // Because Fake delay completes synchronously in ScreenHarness, all 3 1-second ticks run cleanly.
        Assert.Equal(3, harness.Delays.Count(d => d == TimeSpan.FromSeconds(1)));
        Assert.Equal(0, viewModel.RateLimitRemainingSeconds);
        Assert.True(viewModel.CanSendProtectionCommand);

        // 401 during command creation goes through SessionExpiryService
        var expiredCount = 0;
        harness.Session.Expired += () => expiredCount++;
        harness.Api.CreateCommandError = new CloudApiException(401, "unauthorized", "Expired");
        await viewModel.ToggleProtectionCommand.ExecuteAsync(null);

        Assert.Equal(1, expiredCount);
        Assert.False(harness.State.IsLinked);
        Assert.False(viewModel.HasProtectionCard);
        Assert.Equal(CloudErrors.SessionExpired, viewModel.ErrorMessage);
    }

    [Fact]
    public async Task Offline_load_restores_cached_protection_state_with_offline_banner()
    {
        var harness = new ScreenHarness();
        var desktopId = Guid.NewGuid();
        harness.Cache.SaveProtectionState(ActiveProtection(
            desktopId,
            enabled: true,
            source: ProtectionStateSource.Schedule));
        harness.Api.DailyError = new HttpRequestException("offline");
        harness.Api.ProtectionStateError = new HttpRequestException("offline");

        var viewModel = harness.Overview();
        await viewModel.LoadAsync();

        Assert.True(viewModel.IsShowingCachedData);
        Assert.True(viewModel.HasProtectionCard);
        Assert.True(viewModel.IsProtectionActive);
        Assert.Equal("Nguồn: Theo lịch", viewModel.ProtectionSourceText);
        Assert.Contains("10:00 17/11/2026", viewModel.CachedBannerText);

        // Unlinking clears cached banner and protection card immediately.
        harness.State.IsLinked = false;
        await viewModel.LoadAsync();
        Assert.False(viewModel.IsShowingCachedData);
        Assert.Equal(string.Empty, viewModel.CachedBannerText);
        Assert.False(viewModel.HasProtectionCard);
    }

    [Fact]
    public async Task Biometric_prompt_blocks_reentrant_commands_and_aborts_if_family_changes_mid_auth()
    {
        var harness = new ScreenHarness();
        var desktopId = Guid.NewGuid();
        harness.Api.ProtectionStateResult = ActiveProtection(desktopId, enabled: true);

        var viewModel = harness.Overview();
        await viewModel.LoadAsync();

        var authTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.ProtectionAuth.AuthorizeDisableHandler = _ => authTcs.Task;

        var firstCommand = viewModel.ToggleProtectionCommand.ExecuteAsync(null);
        Assert.False(viewModel.CanSendProtectionCommand);

        // Concurrent tap while biometric dialog is open must be ignored.
        await viewModel.RetryProtectionCommand.ExecuteAsync(null);
        Assert.Equal(1, harness.ProtectionAuth.AuthorizeDisableCalls);

        // Simulate family re-pairing while the biometric prompt was open -> command must abort safely.
        harness.State.FamilyId = Guid.NewGuid();
        authTcs.SetResult(true);
        await firstCommand;

        Assert.Empty(harness.Api.CreatedCommands);
        Assert.True(viewModel.CanSendProtectionCommand);
    }

    private static ProtectionStateDto ActiveProtection(
        Guid desktopId,
        bool enabled,
        ProtectionStateSource source = ProtectionStateSource.Manual) =>
        new(
            desktopId,
            "PC Học tập",
            HasState: true,
            Enabled: enabled,
            Source: source,
            ScheduleOverrideUntilUtc: null,
            LastChangedAtUtc: ScreenHarness.Now.AddMinutes(-5),
            UpdatedAtUtc: ScreenHarness.Now.AddMinutes(-1),
            LastSeenAtUtc: ScreenHarness.Now.AddSeconds(-30),
            ServerTimeUtc: ScreenHarness.Now);
}
