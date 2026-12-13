using EduFocus.Service.Hosting;
using FluentAssertions;

namespace EduFocus.Service.Tests;

public sealed class WindowsServiceHostTests
{
    [Fact]
    public async Task AdvancePendingCheckpointsAsync_emits_incrementing_checkpoints_during_long_startup()
    {
        WindowsServiceHost.WaitHintMs.Should().BeGreaterThanOrEqualTo(45_000);

        var reported = new List<uint>();
        var checkpoint = 2u;
        using var cts = new CancellationTokenSource();

        var loop = WindowsServiceHost.AdvancePendingCheckpointsAsync(
            TimeSpan.FromMilliseconds(20),
            shouldReport: () => true,
            reportCheckpoint: next =>
            {
                lock (reported)
                {
                    reported.Add(next);
                    if (reported.Count >= 3)
                        cts.Cancel();
                }
            },
            nextCheckpoint: () => Interlocked.Increment(ref checkpoint),
            cts.Token);

        await loop.WaitAsync(TimeSpan.FromSeconds(5));

        reported.Should().HaveCountGreaterThanOrEqualTo(3);
        reported.Take(3).Should().Equal(3u, 4u, 5u);
    }

    [Fact]
    public async Task AdvancePendingCheckpointsAsync_stops_reporting_when_stop_is_requested()
    {
        var reported = new List<uint>();
        var checkpoint = 1u;
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(80));

        await WindowsServiceHost.AdvancePendingCheckpointsAsync(
            TimeSpan.FromMilliseconds(20),
            shouldReport: () => false,
            reportCheckpoint: reported.Add,
            nextCheckpoint: () => Interlocked.Increment(ref checkpoint),
            cts.Token);

        reported.Should().BeEmpty();
    }

    [Fact]
    public async Task ServiceHealthProbe_returns_ExitDegraded_on_unreachable_pipe_or_ProtectionFailed_and_ReadOnlyHealth_pipe_blocks_mutations()
    {
        const uint ServiceRunning = 4u;

        // 1. Running SCM service with unreachable/rejected pipe MUST return ExitDegraded (3), never false ExitHealthy (0):
        var unreachable = ServiceHealthProbe.EvaluateHealth(ServiceRunning, serviceInfo: null);
        unreachable.ExitCode.Should().Be(ServiceHealthProbe.ExitDegraded);

        var failedInfo = new EduFocus.Ports.ServiceControl.ProtectionServiceInfo(
            "2.0.5", 1234, DateTimeOffset.UtcNow, true, null, EduFocus.Ports.ServiceControl.ServiceHealthState.ProtectionFailed, "hosts write failed");
        ServiceHealthProbe.EvaluateHealth(ServiceRunning, failedInfo).ExitCode.Should().Be(ServiceHealthProbe.ExitDegraded);

        var healthyInfo = new EduFocus.Ports.ServiceControl.ProtectionServiceInfo(
            "2.0.5", 1234, DateTimeOffset.UtcNow, true, DateTimeOffset.UtcNow, EduFocus.Ports.ServiceControl.ServiceHealthState.Healthy, null);
        ServiceHealthProbe.EvaluateHealth(ServiceRunning, healthyInfo).ExitCode.Should().Be(ServiceHealthProbe.ExitHealthy);

        // 2. ReadOnlyHealth pipe client can call Ping/Status, but mutating Enable/Disable commands are rejected with Unauthorized!
        var pipeName = $"edufocus-health-test-{Guid.NewGuid():N}";
        var protection = new EduFocus.Service.Tests.TestSupport.RecordingProtectionUseCase();
        var authorizer = new EduFocus.Service.Control.ServiceRequestAuthorizer();
        var runtimeStatus = new EduFocus.Service.Runtime.ServiceRuntimeStatus();
        runtimeStatus.MarkStarted(DateTimeOffset.UtcNow);
        var handler = new EduFocus.Service.Control.ServiceCommandHandler(protection, authorizer, runtimeStatus, TimeProvider.System);

        await using var server = new EduFocus.Infrastructure.ServiceControl.ServiceControlServer(
            new EduFocus.Infrastructure.ServiceControl.ServiceControlServerOptions
            {
                PipeName = pipeName,
                AllowCurrentUser = true,
                RequestTimeout = TimeSpan.FromSeconds(5),
            },
            handler,
            new ReadOnlyStubVerifier(),
            new EduFocus.Service.Tests.TestSupport.RecordingLogger());
        await server.StartAsync();

        var client = new EduFocus.Infrastructure.ServiceControl.ServiceControlClient(
            new EduFocus.Infrastructure.ServiceControl.ServiceControlClientOptions
            {
                PipeName = pipeName,
                RequireParentAuthorization = false,
                ConnectTimeout = TimeSpan.FromSeconds(3),
                RequestTimeout = TimeSpan.FromSeconds(3),
            });

        var pingInfo = await client.GetServiceInfoAsync();
        pingInfo.Health.Should().Be(EduFocus.Ports.ServiceControl.ServiceHealthState.Healthy);

        var act = () => client.EnableAsync();
        await act.Should().ThrowAsync<EduFocus.Ports.Security.ParentAuthorizationException>();
        protection.Commands.Should().BeEmpty();
    }

    private sealed class ReadOnlyStubVerifier : EduFocus.Infrastructure.ServiceControl.IPipeClientVerifier
    {
        public bool IsAllowed(System.IO.Pipes.NamedPipeServerStream pipe, out string reason)
        {
            reason = "read-only";
            return false;
        }

        public EduFocus.Infrastructure.ServiceControl.PipeClientAccess Verify(
            System.IO.Pipes.NamedPipeServerStream pipe,
            out string reason)
        {
            reason = string.Empty;
            return EduFocus.Infrastructure.ServiceControl.PipeClientAccess.ReadOnlyHealth;
        }
    }
}
