using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Services;
using EduFocus.WPF.ViewModels;
using FluentAssertions;

namespace EduFocus.WPF.Tests;

public sealed class ProtectionStatusRemoteBannerTests
{
    [Fact]
    public void Remote_command_updates_status_and_displays_dismissible_student_banner()
    {
        var vm = new ProtectionStatusViewModel(
            new StubProtection(),
            new NullLogger(),
            TimeProvider.System);

        var enableResult = new ProtectionOperationResult(
            new ProtectionStatus(true, DateTime.UtcNow, true),
            Changed: true,
            Warnings: []);
        vm.NotifyRemoteCommandApplied(enableResult, enabled: true);

        vm.IsEnabled.Should().BeTrue();
        vm.HasRemoteNotice.Should().BeTrue();
        vm.RemoteNoticeText.Should().Be("Phụ huynh đã bật bảo vệ từ xa.");

        var disableResult = new ProtectionOperationResult(
            new ProtectionStatus(false, null, true),
            Changed: true,
            Warnings: []);
        vm.NotifyRemoteCommandApplied(disableResult, enabled: false);

        vm.IsEnabled.Should().BeFalse();
        vm.HasRemoteNotice.Should().BeTrue();
        vm.RemoteNoticeText.Should().Be("Phụ huynh đã tắt bảo vệ từ xa.");

        vm.DismissRemoteNoticeCommand.Execute(null);
        vm.HasRemoteNotice.Should().BeFalse();
        vm.RemoteNoticeText.Should().BeEmpty();
    }

    [Fact]
    public void Degraded_protection_status_shows_warning_banner_and_never_claims_healthy_protection()
    {
        var vm = new ProtectionStatusViewModel(
            new StubProtection(),
            new NullLogger(),
            TimeProvider.System);

        var degradedStatus = new ProtectionStatus(
            IsEnabled: true,
            ActiveSessionStartedAtUtc: null,
            MonitoringEnabled: true,
            IsDegraded: true,
            DegradedReason: "Không thể áp dụng đầy đủ engine bảo vệ.");

        // Simulate ServiceStatusPoller polling GetStatusAsync with an empty per-call warning list.
        vm.Apply(degradedStatus, []);

        vm.IsEnabled.Should().BeTrue();
        vm.IsDegraded.Should().BeTrue();
        vm.IsHealthyEnabled.Should().BeFalse();
        vm.ShowWarningState.Should().BeTrue();
        vm.HeadlineText.Should().Be("Bảo vệ đang gặp sự cố");
        vm.HasWarning.Should().BeTrue();
        vm.WarningText.Should().Contain("Không thể áp dụng đầy đủ engine bảo vệ");
    }

    private sealed class StubProtection : IProtectionUseCase
    {
        public Task<ProtectionStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtectionStatus(false, null, true));

        public Task<ProtectionOperationResult> EnableAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtectionOperationResult(new ProtectionStatus(true, DateTime.UtcNow, true), true, []));

        public Task<ProtectionOperationResult> DisableAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtectionOperationResult(new ProtectionStatus(false, null, true), true, []));

        public Task<ProtectionOperationResult> DisableForExitAsync(CancellationToken cancellationToken = default) =>
            DisableAsync(cancellationToken);

        public Task<ProtectionOperationResult> ReconcileAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtectionOperationResult(new ProtectionStatus(false, null, true), false, []));

        public Task<ProtectionOperationResult> EnableForScheduleAsync(CancellationToken cancellationToken = default) =>
            EnableAsync(cancellationToken);

        public Task<ProtectionOperationResult> DisableForScheduleAsync(CancellationToken cancellationToken = default) =>
            DisableAsync(cancellationToken);
    }

    private sealed class NullLogger : IAppLogger
    {
        public void Info(string category, string message) { }
        public void Warning(string category, string message) { }
        public void Error(string category, string message, Exception? exception = null) { }
    }
}
