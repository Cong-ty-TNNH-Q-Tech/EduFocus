using EduFocus.Cloud.Contracts.Commands;
using EduFocus.Cloud.Contracts.Protection;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Tests.TestSupport;

namespace EduFocus.Parent.Tests.Presentation;

public sealed class RemoteControlViewModelTests
{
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

        var viewModel = harness.RemoteControl();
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

        // Simulate desktop offline (> 2 minutes) and disabled remotely with a schedule override.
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

        harness.ProtectionAuth.AuthorizeDisableResult = false;
        var viewModel = harness.RemoteControl();
        await viewModel.LoadAsync();

        await viewModel.ToggleProtectionCommand.ExecuteAsync(null);

        Assert.Equal(1, harness.ProtectionAuth.AuthorizeDisableCalls);
        Assert.Empty(harness.Api.CreatedCommands);
        Assert.True(viewModel.IsProtectionActive);

        // Missing auth service also fails closed and sends zero command requests.
        var noAuthViewModel = harness.RemoteControl(withProtectionAuth: false);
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

        var viewModel = harness.RemoteControl();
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

        var viewModel = harness.RemoteControl();
        await viewModel.LoadAsync();
        Assert.False(viewModel.IsDesktopOnline);

        harness.Api.CreateCommandResult = new CommandDto(
            commandId,
            desktopId,
            Guid.NewGuid(),
            RemoteCommandKind.DisableProtection,
            RemoteCommandStatus.Pending,
            ScreenHarness.Now,
            ScreenHarness.Now.AddMinutes(5));
        for (var i = 0; i < RemoteControlViewModel.MaxCommandPollAttempts; i++)
        {
            harness.Api.PollCommandSequence.Enqueue(harness.Api.CreateCommandResult);
        }

        await viewModel.ToggleProtectionCommand.ExecuteAsync(null);

        Assert.Equal(RemoteControlViewModel.MaxCommandPollAttempts, harness.Api.PolledCommands.Count);
        Assert.True(viewModel.IsProtectionActive);
        Assert.False(viewModel.HasCommandSuccess);
        Assert.True(viewModel.CanRetryCommand);
        Assert.Contains("ngoại tuyến", viewModel.CommandErrorMessage);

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

        var viewModel = harness.RemoteControl();
        await viewModel.LoadAsync();

        harness.Api.CreateCommandError = new CloudApiException(409, "command_pending", "Conflict");
        await viewModel.ToggleProtectionCommand.ExecuteAsync(null);
        Assert.Equal("Đang có lệnh chờ trên máy tính.", viewModel.CommandErrorMessage);
        Assert.True(viewModel.CanRetryCommand);

        harness.Delays.Clear();
        harness.Api.CreateCommandError = new CloudApiException(
            429,
            "rate_limited",
            "Too Many Requests",
            retryAfter: TimeSpan.FromSeconds(3));
        await viewModel.ToggleProtectionCommand.ExecuteAsync(null);

        Assert.Equal(3, harness.Delays.Count(d => d == TimeSpan.FromSeconds(1)));
        Assert.Equal(0, viewModel.RateLimitRemainingSeconds);
        Assert.True(viewModel.CanSendProtectionCommand);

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
        harness.Api.ProtectionStateError = new HttpRequestException("offline");

        var viewModel = harness.RemoteControl();
        await viewModel.LoadAsync();

        Assert.True(viewModel.IsShowingCachedData);
        Assert.True(viewModel.HasProtectionCard);
        Assert.True(viewModel.IsProtectionActive);
        Assert.Equal("Nguồn: Theo lịch", viewModel.ProtectionSourceText);
        Assert.Contains("10:00 17/11/2026", viewModel.CachedBannerText);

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

        var viewModel = harness.RemoteControl();
        await viewModel.LoadAsync();

        var authTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.ProtectionAuth.AuthorizeDisableHandler = _ => authTcs.Task;

        var firstCommand = viewModel.ToggleProtectionCommand.ExecuteAsync(null);
        Assert.False(viewModel.CanSendProtectionCommand);

        await viewModel.RetryProtectionCommand.ExecuteAsync(null);
        Assert.Equal(1, harness.ProtectionAuth.AuthorizeDisableCalls);

        harness.State.FamilyId = Guid.NewGuid();
        authTcs.SetResult(true);
        await firstCommand;

        Assert.Empty(harness.Api.CreatedCommands);
        Assert.True(viewModel.CanSendProtectionCommand);
    }

    [Fact]
    public async Task Open_live_snapshot_raises_target_device_and_name_when_ready()
    {
        var harness = new ScreenHarness();
        var desktopId = Guid.NewGuid();
        harness.Api.ProtectionStateResult = ActiveProtection(desktopId, enabled: true);

        var viewModel = harness.RemoteControl();
        (Guid DeviceId, string Name)? requested = null;
        viewModel.LiveSnapshotRequested += (id, name) => requested = (id, name);

        // Before load, TargetDesktopDeviceId is Guid.Empty -> does not fire.
        viewModel.OpenLiveSnapshotCommand.Execute(null);
        Assert.Null(requested);

        await viewModel.LoadAsync();
        Assert.True(viewModel.CanOpenLiveSnapshot);

        viewModel.OpenLiveSnapshotCommand.Execute(null);
        Assert.Equal((desktopId, "PC Học tập"), requested);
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
