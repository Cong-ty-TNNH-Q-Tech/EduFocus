using System.IO;
using System.Security;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.ServiceControl;
using EduFocus.UseCases.Protection;
using EduFocus.WPF.Services;
using EduFocus.WPF.ViewModels;
using FluentAssertions;

namespace EduFocus.WPF.Tests;

public sealed class WatchdogAndSupervisionTests
{
    [Fact]
    public void ServiceInstallationProbe_is_fail_safe_on_registry_errors_and_active_pipe()
    {
        ServiceInstallationProbe.Evaluate(() => ServiceIdentity.ServiceModeEnabled, () => false)
            .Should().BeTrue();

        ServiceInstallationProbe.Evaluate(() => 0, () => false)
            .Should().BeFalse();

        ServiceInstallationProbe.Evaluate(() => null, () => true)
            .Should().BeTrue();

        ServiceInstallationProbe.Evaluate(() => throw new SecurityException("ACL denied"), () => false)
            .Should().BeTrue();

        ServiceInstallationProbe.Evaluate(() => throw new UnauthorizedAccessException("denied"), () => false)
            .Should().BeTrue();

        ServiceInstallationProbe.Evaluate(() => throw new IOException("registry busy"), () => false)
            .Should().BeTrue();
    }

    [Fact]
    public void WatchdogHost_recovers_abandoned_mutex_and_rejects_live_competitor()
    {
        var mutexName = @"Local\EduFocusTestWatchdog_" + Guid.NewGuid().ToString("N");
        var logger = new StubLogger();

        // Simulate a crashed previous watchdog thread that acquired the mutex and terminated without releasing it.
        // The test thread keeps the handle alive so the OS mutex stays abandoned until recovery.
        using var crashedOwnerMutex = new Mutex(initiallyOwned: false, mutexName);
        var crashedOwner = new Thread(() => crashedOwnerMutex.WaitOne())
        {
            IsBackground = true
        };
        crashedOwner.Start();
        crashedOwner.Join();

        // Thread termination releases the last handle lazily on some Windows builds, so retry
        // briefly until the OS marks the orphaned mutex abandoned.
        var recovered = false;
        Mutex? ownedMutex = null;
        for (var attempt = 0; attempt < 50 && !recovered; attempt++)
        {
            recovered = WatchdogHost.TryAcquireWatchdogMutex(mutexName, logger, out ownedMutex);
            if (!recovered)
            {
                Thread.Sleep(20);
            }
        }

        try
        {
            recovered.Should().BeTrue();
            ownedMutex.Should().NotBeNull();
            logger.Warnings.Should().Contain(w => w.Contains("abandoned watchdog mutex"));

            // While ownedMutex is held by this thread, a competing thread must NOT acquire it.
            var secondAcquired = false;
            var competitor = new Thread(() =>
            {
                secondAcquired = WatchdogHost.TryAcquireWatchdogMutex(mutexName, logger, out var second);
                if (secondAcquired)
                {
                    second?.ReleaseMutex();
                    second?.Dispose();
                }
            })
            {
                IsBackground = true
            };
            competitor.Start();
            competitor.Join();

            secondAcquired.Should().BeFalse();
        }
        finally
        {
            ownedMutex?.ReleaseMutex();
            ownedMutex?.Dispose();
        }
    }

    [Fact]
    public async Task ProtectionStatusViewModel_displays_accurate_watchdog_and_service_supervision_states()
    {
        var logger = new StubLogger();
        var serviceVm = new ProtectionStatusViewModel(
            new StubProtectionUseCase(isEnabled: true),
            logger,
            TimeProvider.System,
            new ProtectionHostModeOptions { ServiceManaged = true });
        await serviceVm.RefreshAsync();
        serviceVm.SupervisionStatusText.Should().Contain("EduFocusProtection");
        serviceVm.IsSupervisionWarning.Should().BeFalse();

        var runtime = new StubWatchdogRuntime { IsRunning = true };
        var autoStart = new StubWatchdogAutoStart
        {
            Status = new WatchdogTaskStatus(LogonTaskRegistered: true, HealthTaskRegistered: true, CanManageTasks: true)
        };
        var watchdogVm = new ProtectionStatusViewModel(
            new StubProtectionUseCase(isEnabled: true),
            logger,
            TimeProvider.System,
            new ProtectionHostModeOptions { ServiceManaged = false },
            runtime,
            autoStart);
        await watchdogVm.RefreshAsync();
        watchdogVm.SupervisionStatusText.Should().Contain("Watchdog đang hoạt động").And.Contain("Task Scheduler");
        watchdogVm.IsSupervisionWarning.Should().BeFalse();

        runtime.IsRunning = false;
        await watchdogVm.RefreshAsync();
        watchdogVm.IsSupervisionWarning.Should().BeTrue();
        watchdogVm.SupervisionStatusText.Should().Contain("Watchdog chưa chạy");
    }

    private sealed class StubProtectionUseCase(bool isEnabled) : IProtectionUseCase
    {
        private readonly ProtectionStatus _status = new(
            isEnabled,
            isEnabled ? DateTime.UtcNow : null,
            MonitoringEnabled: true);

        public Task<ProtectionStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(_status);

        public Task<ProtectionOperationResult> EnableAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtectionOperationResult(_status, true, []));

        public Task<ProtectionOperationResult> DisableAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtectionOperationResult(_status with { IsEnabled = false }, true, []));

        public Task<ProtectionOperationResult> DisableForExitAsync(CancellationToken cancellationToken = default) =>
            DisableAsync(cancellationToken);

        public Task<ProtectionOperationResult> ReconcileAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtectionOperationResult(_status, false, []));

        public Task<ProtectionOperationResult> EnableForScheduleAsync(CancellationToken cancellationToken = default) =>
            EnableAsync(cancellationToken);

        public Task<ProtectionOperationResult> DisableForScheduleAsync(CancellationToken cancellationToken = default) =>
            DisableAsync(cancellationToken);
    }

    private sealed class StubWatchdogRuntime : IWatchdogRuntimePort
    {
        public bool IsRunning { get; set; }

        public bool EnsureStarted() => IsRunning = true;

        public void NotifySessionEnding()
        {
        }

        public Task<bool> RequestStopAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            IsRunning = false;
            return Task.FromResult(true);
        }
    }

    private sealed class StubWatchdogAutoStart : IWatchdogAutoStartPort
    {
        public WatchdogTaskStatus Status { get; set; } = new(false, false, false);

        public Task SynchronizeAsync(WatchdogRegistrationMode mode, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task<WatchdogTaskStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Status);
    }

    private sealed class StubLogger : IAppLogger
    {
        public List<string> Warnings { get; } = [];

        public void Info(string category, string message)
        {
        }

        public void Warning(string category, string message) => Warnings.Add(message);

        public void Error(string category, string message, Exception? exception = null)
        {
        }
    }
}
