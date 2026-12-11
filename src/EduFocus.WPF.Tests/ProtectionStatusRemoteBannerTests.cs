using EduFocus.Infrastructure.ServiceControl;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.ServiceControl;
using EduFocus.UseCases.Protection;
using EduFocus.WPF.Services;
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

    [Fact]
    public async Task ServiceStatusPoller_surfaces_remote_commands_executed_by_background_service()
    {
        var pipeName = $"EduFocus.PollerRemoteTest.{Guid.NewGuid():N}";
        var now = DateTimeOffset.UtcNow;
        var initialCmdId = Guid.NewGuid();
        var nextCmdId = Guid.NewGuid();

        var handler = new FakeStatusPipeHandler
        {
            Status = new ProtectionStatus(true, now.UtcDateTime, true),
            Info = new ProtectionServiceInfo(
                "2.7.0",
                Environment.ProcessId,
                now.AddMinutes(-10),
                ProtectionEnabled: true,
                ActiveSessionStartedAtUtc: now.AddMinutes(-1),
                Health: ServiceHealthState.Healthy,
                LastRemoteCommandId: initialCmdId,
                LastRemoteCommandEnabled: true,
                LastRemoteCommandAtUtc: now.AddSeconds(-30)),
        };

        await using var server = new ServiceControlServer(
            new ServiceControlServerOptions
            {
                PipeName = pipeName,
                AllowCurrentUser = true,
                RequestTimeout = TimeSpan.FromSeconds(5),
            },
            handler,
            new AllowAllPipeVerifier(),
            new NullLogger());
        await server.StartAsync();

        var client = new ServiceControlClient(new ServiceControlClientOptions
        {
            PipeName = pipeName,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            RequestTimeout = TimeSpan.FromSeconds(5),
            RequireParentAuthorization = false,
        });

        var vm = new ProtectionStatusViewModel(client, new NullLogger(), TimeProvider.System);
        var monitoring = new ServiceMonitoringCoordinator(
            new NoOpSessions(),
            new NoOpMonitor(),
            new NoOpPipeline(),
            new NoOpActivity(),
            new NullLogger());

        var observed = new List<bool>();
        using var poller = new ServiceStatusPoller(
            client,
            vm,
            monitoring,
            new NullLogger(),
            client,
            TimeProvider.System,
            onRemoteCommandObserved: (result, enabled) =>
            {
                observed.Add(enabled);
                vm.NotifyRemoteCommandApplied(result, enabled);
            },
            createDispatcherTimer: false);

        // First poll observes a recent (<5m) remote enable executed while the UI was closed.
        await poller.RefreshOnceAsync();
        observed.Should().Equal(true);
        vm.HasRemoteNotice.Should().BeTrue();
        vm.RemoteNoticeText.Should().Be("Phụ huynh đã bật bảo vệ từ xa.");

        // Repeating the poll with the same command id must not re-fire notifications.
        vm.DismissRemoteNoticeCommand.Execute(null);
        await poller.RefreshOnceAsync();
        observed.Should().Equal(true);
        vm.HasRemoteNotice.Should().BeFalse();

        // A new remote disable executed by the service triggers the banner once.
        handler.Status = new ProtectionStatus(false, null, true);
        handler.Info = handler.Info with
        {
            ProtectionEnabled = false,
            ActiveSessionStartedAtUtc = null,
            LastRemoteCommandId = nextCmdId,
            LastRemoteCommandEnabled = false,
            LastRemoteCommandAtUtc = DateTimeOffset.UtcNow,
        };

        await poller.RefreshOnceAsync();
        observed.Should().Equal(true, false);
        vm.IsEnabled.Should().BeFalse();
        vm.HasRemoteNotice.Should().BeTrue();
        vm.RemoteNoticeText.Should().Be("Phụ huynh đã tắt bảo vệ từ xa.");
    }

    private sealed class FakeStatusPipeHandler : IServiceControlHandler
    {
        public required ProtectionStatus Status { get; set; }
        public required ProtectionServiceInfo Info { get; set; }

        public Task<ServiceControlResponse> HandleAsync(
            ServiceControlRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(ServiceControlResponse.Success(service: Info, status: Status));
    }

    private sealed class AllowAllPipeVerifier : IPipeClientVerifier
    {
        public bool IsAllowed(System.IO.Pipes.NamedPipeServerStream pipe, out string reason)
        {
            reason = string.Empty;
            return true;
        }
    }

    private sealed class NoOpSessions : EduFocus.Ports.Outbound.Persistence.IStudySessionRepository
    {
        public Task<EduFocus.Domain.Entities.StudySession?> GetActiveAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<EduFocus.Domain.Entities.StudySession?>(null);
        public Task<EduFocus.Domain.Entities.StudySession?> GetByIdAsync(EduFocus.Domain.ValueObjects.StudySessionId sessionId, CancellationToken cancellationToken = default) =>
            Task.FromResult<EduFocus.Domain.Entities.StudySession?>(null);
        public Task<IReadOnlyList<EduFocus.Domain.Entities.StudySession>> ListEndedSinceAsync(DateTime endedSinceUtc, int maxCount, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<EduFocus.Domain.Entities.StudySession>>([]);
        public Task<EduFocus.Domain.Reports.DailyStudySummary?> GetDailySummaryAsync(DateOnly localDate, CancellationToken cancellationToken = default) =>
            Task.FromResult<EduFocus.Domain.Reports.DailyStudySummary?>(null);
        public Task<IReadOnlyList<EduFocus.Domain.Entities.StudySession>> ListByLocalDateRangeAsync(DateOnly startLocalDate, DateOnly endLocalDate, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<EduFocus.Domain.Entities.StudySession>>([]);
        public Task AddAsync(EduFocus.Domain.Entities.StudySession session, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UpdateAsync(EduFocus.Domain.Entities.StudySession session, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> RecordHeartbeatAsync(EduFocus.Domain.ValueObjects.StudySessionId sessionId, DateTime heartbeatAtUtc, int activeSeconds, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<bool> IncrementBlockedAttemptCountAsync(EduFocus.Domain.ValueObjects.StudySessionId sessionId, DateTime nowUtc, int count = 1, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<bool> AddActivitySecondsAsync(EduFocus.Domain.ValueObjects.StudySessionId sessionId, EduFocus.Domain.Enums.ActivityCategory category, int categorySeconds, int idleSeconds, int onlineClassSeconds, int monitoringEligibleSeconds, DateTime nowUtc, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<bool> AddAttentionSecondsAsync(EduFocus.Domain.ValueObjects.StudySessionId sessionId, EduFocus.Domain.Attention.AttentionState state, int seconds, double? confidence, DateTime nowUtc, CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<bool> SetMonitoringEnabledAsync(EduFocus.Domain.ValueObjects.StudySessionId sessionId, bool monitoringEnabled, DateTime nowUtc, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    private sealed class NoOpActivity : IActivityUseCase
    {
        public bool IsRunning => false;
        public Task StartAsync(EduFocus.Domain.ValueObjects.StudySessionId sessionId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RefreshSettingsAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> SampleOnceAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    private sealed class NoOpPipeline : IAttentionPipelineUseCase
    {
        public bool IsRunning => false;
        public event EventHandler<AttentionSample>? SampleProduced { add { } remove { } }
        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<AttentionSample> SampleOnceAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AttentionSample(DateTimeOffset.UtcNow, CameraFailureKind.NotStarted, null, 0, 0, 0, null));
    }

    private sealed class NoOpMonitor : IAttentionMonitorUseCase
    {
        public bool IsRunning => false;
        public EduFocus.Domain.Attention.AttentionState? CurrentState => null;
        public Task StartAsync(EduFocus.Domain.ValueObjects.StudySessionId sessionId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> ProcessAsync(AttentionSample sample, CancellationToken cancellationToken = default) => Task.FromResult(false);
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
