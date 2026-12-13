using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.ValueObjects;
using EduFocus.Infrastructure.Cloud;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.Protection;
using EduFocus.Ports.Security;
using FluentAssertions;

namespace EduFocus.Infrastructure.Tests.Cloud;

public sealed class CloudCommandWorkerTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 17, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid FamilyId = Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7");
    private static readonly Guid DesktopDeviceId = Guid.Parse("3f2504e0-4f89-41d3-9a0c-0305e82c3301");
    private static readonly Guid MobileDeviceId = Guid.Parse("9b2d4a3e-6c1f-4d5a-8b7c-2e1f0a9d8c7b");
    private static readonly Guid CommandId = Guid.Parse("11112222-3333-4444-5555-666677778888");
    private const string Token = "efd_desktop_token_must_never_leak";
    private const string CloudBaseUrl = "https://cloud.example.com";

    [Fact]
    public async Task Unlinked_worker_does_not_poll_the_network()
    {
        var harness = new Harness(linked: false);

        var step = await harness.Worker.RunOnceAsync();

        step.Status.Should().Be(CloudCommandStepStatus.Unlinked);
        harness.Sync.PollCalls.Should().Be(0);
    }

    [Fact]
    public async Task Enable_and_disable_commands_execute_report_result_and_notify_ui()
    {
        var harness = new Harness();
        var enableCommandId = Guid.NewGuid();
        var disableCommandId = Guid.NewGuid();

        harness.Sync.PendingCommands.Enqueue(new CloudRemoteCommand(
            enableCommandId,
            DesktopDeviceId,
            MobileDeviceId,
            CloudRemoteCommandKind.EnableProtection,
            Start,
            Start.AddMinutes(5),
            Start));

        var enableStep = await harness.Worker.RunOnceAsync();

        enableStep.Status.Should().Be(CloudCommandStepStatus.Executed);
        harness.Protection.EnableCalls.Should().Be(1);
        harness.Protection.SawRemoteAuthDuringCall.Should().BeTrue();
        harness.Authorizer.IsAuthenticated.Should().BeFalse();
        harness.ExecutedCommands.Items.Should().ContainKey(enableCommandId);
        harness.Sync.ReportedResults.Should().ContainSingle(r =>
            r.CommandId == enableCommandId
            && r.Result.Status == CloudRemoteCommandOutcome.Succeeded
            && r.Result.Code == "ok");
        harness.UiNotifications.Should().ContainSingle().Which.Enabled.Should().BeTrue();

        harness.Sync.PendingCommands.Enqueue(new CloudRemoteCommand(
            disableCommandId,
            DesktopDeviceId,
            MobileDeviceId,
            CloudRemoteCommandKind.DisableProtection,
            Start.AddMinutes(1),
            Start.AddMinutes(6),
            Start.AddMinutes(1)));

        var disableStep = await harness.Worker.RunOnceAsync();

        disableStep.Status.Should().Be(CloudCommandStepStatus.Executed);
        harness.Protection.DisableCalls.Should().Be(1);
        harness.Sync.ReportedResults.Should().Contain(r =>
            r.CommandId == disableCommandId
            && r.Result.Status == CloudRemoteCommandOutcome.Succeeded
            && r.Result.Code == "ok");
        harness.UiNotifications.Should().HaveCount(2);
        harness.UiNotifications[1].Enabled.Should().BeFalse();
    }

    [Fact]
    public async Task Duplicate_command_id_is_not_re_executed_and_only_re_reports_stored_result()
    {
        var harness = new Harness();
        await harness.ExecutedCommands.AddAsync(CloudExecutedCommand.Create(
            CommandId,
            "disable_protection",
            "succeeded",
            "ok",
            Start.UtcDateTime));

        harness.Sync.PendingCommands.Enqueue(new CloudRemoteCommand(
            CommandId,
            DesktopDeviceId,
            MobileDeviceId,
            CloudRemoteCommandKind.DisableProtection,
            Start,
            Start.AddMinutes(5),
            Start));

        var step = await harness.Worker.RunOnceAsync();

        step.Status.Should().Be(CloudCommandStepStatus.DuplicateAcked);
        harness.Protection.DisableCalls.Should().Be(0);
        harness.Sync.ReportedResults.Should().ContainSingle(r =>
            r.CommandId == CommandId
            && r.Result.Status == CloudRemoteCommandOutcome.Succeeded
            && r.Result.Code == "ok");
    }

    [Fact]
    public async Task Monotonic_clock_floor_rejects_expired_command_even_when_wall_clock_is_rolled_back()
    {
        var harness = new Harness();

        // Establish baseline with an initial command at T = Start.
        var warmupId = Guid.NewGuid();
        harness.Sync.PendingCommands.Enqueue(new CloudRemoteCommand(
            warmupId,
            DesktopDeviceId,
            MobileDeviceId,
            CloudRemoteCommandKind.EnableProtection,
            Start,
            Start.AddMinutes(5),
            ServerTimeUtc: Start));
        await harness.Worker.RunOnceAsync();

        // Advance monotonic tick by 10 minutes, while rolling back wall clock by 1 hour!
        harness.Monotonic.Advance(TimeSpan.FromMinutes(10));
        harness.Time.SetUtcNow(Start.AddHours(-1));

        harness.Sync.PendingCommands.Enqueue(new CloudRemoteCommand(
            CommandId,
            DesktopDeviceId,
            MobileDeviceId,
            CloudRemoteCommandKind.DisableProtection,
            Start,
            ExpiresAtUtc: Start.AddMinutes(5),
            ServerTimeUtc: null));

        var step = await harness.Worker.RunOnceAsync();

        step.Status.Should().Be(CloudCommandStepStatus.RejectedOrExpired);
        harness.Protection.DisableCalls.Should().Be(0);
        harness.Sync.ReportedResults.Should().Contain(r =>
            r.CommandId == CommandId
            && r.Result.Status == CloudRemoteCommandOutcome.Expired
            && r.Result.Code == "expired");
    }

    [Fact]
    public async Task Engine_failure_reports_protection_engine_error_and_persists_idempotency()
    {
        var harness = new Harness();
        harness.Protection.Failure = new ProtectionEngineException("hosts", "hosts write denied");

        harness.Sync.PendingCommands.Enqueue(new CloudRemoteCommand(
            CommandId,
            DesktopDeviceId,
            MobileDeviceId,
            CloudRemoteCommandKind.EnableProtection,
            Start,
            Start.AddMinutes(5),
            Start));

        var step = await harness.Worker.RunOnceAsync();

        step.Status.Should().Be(CloudCommandStepStatus.Executed);
        harness.ExecutedCommands.Items[CommandId].ResultStatus.Should().Be("failed");
        harness.ExecutedCommands.Items[CommandId].ResultCode.Should().Be("protection_engine_error");
        harness.Sync.ReportedResults.Should().ContainSingle(r =>
            r.CommandId == CommandId
            && r.Result.Status == CloudRemoteCommandOutcome.Failed
            && r.Result.Code == "protection_engine_error");
        harness.UiNotifications.Should().BeEmpty();
    }

    [Fact]
    public async Task Network_errors_back_off_2_5_10_seconds_and_rate_limit_honors_retry_after()
    {
        var harness = new Harness();
        harness.Sync.PollFailure = new CloudSyncException(
            CloudErrorCodes.RequestFailed,
            "network down");

        var first = await harness.Worker.RunOnceAsync();
        var second = await harness.Worker.RunOnceAsync();
        var third = await harness.Worker.RunOnceAsync();
        var fourth = await harness.Worker.RunOnceAsync();

        first.Status.Should().Be(CloudCommandStepStatus.Backoff);
        first.NextDelay.Should().Be(TimeSpan.FromSeconds(2));
        second.NextDelay.Should().Be(TimeSpan.FromSeconds(5));
        third.NextDelay.Should().Be(TimeSpan.FromSeconds(10));
        fourth.NextDelay.Should().Be(TimeSpan.FromSeconds(10));

        harness.Sync.PollFailure = new CloudSyncException(
            CloudErrorCodes.RateLimited,
            "slow down",
            statusCode: 429,
            retryAfter: TimeSpan.FromSeconds(42));

        var rateLimited = await harness.Worker.RunOnceAsync();
        rateLimited.Status.Should().Be(CloudCommandStepStatus.Backoff);
        rateLimited.NextDelay.Should().Be(TimeSpan.FromSeconds(42));
    }

    [Fact]
    public async Task Unauthorized_401_marks_re_pair_audits_once_and_pauses_until_link_updates()
    {
        var harness = new Harness();
        harness.Sync.PollFailure = new CloudSyncException(
            CloudErrorCodes.Unauthorized,
            "token revoked",
            statusCode: 401);

        var first = await harness.Worker.RunOnceAsync();
        var second = await harness.Worker.RunOnceAsync();

        first.Status.Should().Be(CloudCommandStepStatus.PausedForAuth);
        second.Status.Should().Be(CloudCommandStepStatus.PausedForAuth);
        harness.Sync.PollCalls.Should().Be(1);
        harness.Links.Stored!.LastError.Should().Be(CloudCommandWorker.RePairMessage);
        harness.Audits.Entries.Should().ContainSingle(a => a.EventType == AuditEventType.CloudSyncFailed);
    }

    [Fact]
    public async Task StopAsync_cancels_in_flight_poll_and_blocks_subsequent_commands()
    {
        var harness = new Harness();
        var pollStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Sync.CustomPollAsync = async ct =>
        {
            pollStarted.TrySetResult(true);
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return null;
        };

        harness.Worker.Start();
        await pollStarted.Task.WaitAsync(TimeSpan.FromSeconds(3));

        await harness.Worker.StopAsync(TimeSpan.FromSeconds(2));

        harness.Sync.CustomPollAsync = null;
        harness.Sync.PendingCommands.Enqueue(new CloudRemoteCommand(
            Guid.NewGuid(),
            DesktopDeviceId,
            MobileDeviceId,
            CloudRemoteCommandKind.EnableProtection,
            Start,
            Start.AddMinutes(5),
            Start));

        var afterStop = await harness.Worker.RunOnceAsync();
        afterStop.Status.Should().Be(CloudCommandStepStatus.Unlinked);
        harness.Protection.EnableCalls.Should().Be(0);

        harness.Worker.Dispose();
    }

    [Fact]
    public async Task NotifyLinkChanged_immediately_cancels_in_flight_25s_long_poll_even_without_pollFilterResolver()
    {
        var harness = new Harness(linked: true);
        var pollEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pollCancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        harness.Sync.CustomPollAsync = async ct =>
        {
            pollEntered.TrySetResult();
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
                return null;
            }
            catch (OperationCanceledException)
            {
                pollCancelled.TrySetResult();
                throw;
            }
        };

        harness.Worker.Start();
        try
        {
            await pollEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            // Unlink link and notify worker (no pollFilterResolver configured, matching EduFocus.WPF):
            harness.Links.Stored!.Unlink(Start.UtcDateTime);
            harness.Worker.NotifyLinkChanged();

            await pollCancelled.Task.WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally
        {
            await harness.Worker.StopAsync(TimeSpan.FromSeconds(2));
            harness.Worker.Dispose();
        }
    }

    private sealed class Harness
    {
        public Harness(bool linked = true)
        {
            Time = new AdjustableTimeProvider(Start);
            Monotonic = new FakeMonotonicClock();
            Authorizer = new StubParentAuthorizer();
            Links = new FakeCloudLinkRepository(linked ? CreateLinked() : null);
            ExecutedCommands = new FakeExecutedCommandRepository();
            Sync = new FakeCommandSyncPort();
            Protection = new FakeProtectionUseCase(Authorizer);
            Audits = new FakeAuditLogRepository();
            Correlation = new StubCorrelationContext();
            Logger = new NullLogger();
            Worker = new CloudCommandWorker(
                Links,
                ExecutedCommands,
                Sync,
                Protection,
                Authorizer,
                Monotonic,
                Audits,
                Correlation,
                Logger,
                Time,
                onRemoteCommandApplied: (result, enabled) => UiNotifications.Add((result, enabled)),
                delay: (_, _) => Task.CompletedTask,
                waitSeconds: 25);
        }

        public AdjustableTimeProvider Time { get; }

        public FakeMonotonicClock Monotonic { get; }

        public StubParentAuthorizer Authorizer { get; }

        public FakeCloudLinkRepository Links { get; }

        public FakeExecutedCommandRepository ExecutedCommands { get; }

        public FakeCommandSyncPort Sync { get; }

        public FakeProtectionUseCase Protection { get; }

        public FakeAuditLogRepository Audits { get; }

        public StubCorrelationContext Correlation { get; }

        public NullLogger Logger { get; }

        public List<(ProtectionOperationResult Result, bool Enabled)> UiNotifications { get; } = [];

        public CloudCommandWorker Worker { get; }

        private static CloudLink CreateLinked()
        {
            var link = CloudLink.CreateDefault(Start.UtcDateTime);
            link.RecordConsent(Start.UtcDateTime);
            link.BeginPairing(
                CloudBaseUrl,
                Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e"),
                "ABCD2345",
                Token,
                Start.AddMinutes(10).UtcDateTime,
                Start.UtcDateTime);
            link.CompletePairing(FamilyId, DesktopDeviceId, Start.UtcDateTime, Start.UtcDateTime);
            return link;
        }
    }

    private sealed class AdjustableTimeProvider(DateTimeOffset initial) : TimeProvider
    {
        private DateTimeOffset _utcNow = initial;

        public override DateTimeOffset GetUtcNow() => _utcNow;

        public void SetUtcNow(DateTimeOffset value) => _utcNow = value;
    }

    private sealed class FakeMonotonicClock : IMonotonicClockPort
    {
        private TimeSpan _elapsed = TimeSpan.FromMinutes(1);

        public TimeSpan GetTickCount() => _elapsed;

        public void Advance(TimeSpan delta) => _elapsed += delta;
    }

    private sealed class StubParentAuthorizer : IParentAuthorizer
    {
        private readonly AsyncLocal<RemoteCommandAuthorization?> _remote = new();

        public bool IsAuthenticated => false;

        public RemoteCommandAuthorization? CurrentRemoteCommand => _remote.Value;

        public void EnsureAuthorized(string operation)
        {
            if (_remote.Value is null)
                throw new ParentAuthorizationException($"Not authorized to {operation}.");
        }

        public void RecordActivity() { }

        public void Lock() { }

        public IDisposable BeginRemoteCommand(Guid commandId, Guid requestedByDeviceId)
        {
            var previous = _remote.Value;
            _remote.Value = new RemoteCommandAuthorization(commandId, requestedByDeviceId);
            return new Scope(() => _remote.Value = previous);
        }

        private sealed class Scope(Action onDispose) : IDisposable
        {
            public void Dispose() => onDispose();
        }
    }

    private sealed class FakeCloudLinkRepository(CloudLink? initial) : ICloudLinkRepository
    {
        public CloudLink? Stored { get; set; } = initial;

        public Task<CloudLink?> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Stored);

        public Task AddAsync(CloudLink link, CancellationToken cancellationToken = default)
        {
            Stored = link;
            return Task.CompletedTask;
        }

        public Task UpdateAsync(CloudLink link, CancellationToken cancellationToken = default)
        {
            Stored = link;
            return Task.CompletedTask;
        }

        public Task<bool> TryRecordSyncAsync(
            string desktopToken,
            DateTime lastSyncAtUtc,
            DateTime updatedAtUtc,
            CancellationToken cancellationToken = default)
        {
            if (Stored is null || Stored.DesktopToken != desktopToken)
                return Task.FromResult(false);

            Stored.RecordSync(lastSyncAtUtc, updatedAtUtc);
            return Task.FromResult(true);
        }

        public Task<bool> TryRecordErrorAsync(
            string desktopToken,
            string? message,
            DateTime updatedAtUtc,
            CancellationToken cancellationToken = default)
        {
            if (Stored is null || Stored.DesktopToken != desktopToken)
                return Task.FromResult(false);

            Stored.RecordError(message ?? string.Empty, updatedAtUtc);
            return Task.FromResult(true);
        }
    }

    private sealed class FakeExecutedCommandRepository : ICloudExecutedCommandRepository
    {
        public Dictionary<Guid, CloudExecutedCommand> Items { get; } = [];

        public Task<CloudExecutedCommand?> GetAsync(Guid commandId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Items.GetValueOrDefault(commandId));

        public Task AddAsync(CloudExecutedCommand command, CancellationToken cancellationToken = default)
        {
            Items[command.CommandId] = command;
            return Task.CompletedTask;
        }

        public Task<int> DeleteOlderThanAsync(DateTime cutoffUtc, CancellationToken cancellationToken = default)
        {
            var old = Items.Values.Where(x => x.AppliedAtUtc < cutoffUtc).Select(x => x.CommandId).ToList();
            foreach (var id in old)
                Items.Remove(id);
            return Task.FromResult(old.Count);
        }

        public Task ClearAsync(CancellationToken cancellationToken = default)
        {
            Items.Clear();
            return Task.CompletedTask;
        }
    }

    private sealed class FakeCommandSyncPort : ICloudSyncPort
    {
        public Queue<CloudRemoteCommand?> PendingCommands { get; } = [];

        public CloudSyncException? PollFailure { get; set; }

        public Func<CancellationToken, Task<CloudRemoteCommand?>>? CustomPollAsync { get; set; }

        public int PollCalls { get; private set; }

        public List<(Guid CommandId, CloudRemoteCommandResult Result)> ReportedResults { get; } = [];

        public Task<CloudRemoteCommand?> PollPendingCommandAsync(
            Uri cloudBaseUrl,
            string desktopToken,
            int waitSeconds,
            CancellationToken cancellationToken = default)
        {
            PollCalls++;
            if (CustomPollAsync is not null)
                return CustomPollAsync(cancellationToken);

            if (PollFailure is not null)
                throw PollFailure;

            return Task.FromResult(PendingCommands.Count > 0 ? PendingCommands.Dequeue() : null);
        }

        public Task ReportCommandResultAsync(
            Uri cloudBaseUrl,
            string desktopToken,
            Guid commandId,
            CloudRemoteCommandResult result,
            CancellationToken cancellationToken = default)
        {
            ReportedResults.Add((commandId, result));
            return Task.CompletedTask;
        }

        public Task<CloudPairingSession> CreatePairingSessionAsync(
            Uri cloudBaseUrl,
            CloudPairingRequest request,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<CloudPairingSessionStatus> GetPairingSessionStatusAsync(
            Uri cloudBaseUrl,
            Guid sessionId,
            string desktopToken,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<CloudRemoteLinkStatus> GetLinkStatusAsync(
            Uri cloudBaseUrl,
            string desktopToken,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<CloudSyncBatchResult> SendEventsAsync(
            Uri cloudBaseUrl,
            string desktopToken,
            IReadOnlyList<CloudSyncEvent> events,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task RevokeDeviceAsync(
            Uri cloudBaseUrl,
            string desktopToken,
            Guid deviceId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task DeleteFamilyAsync(
            Uri cloudBaseUrl,
            string desktopToken,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeProtectionUseCase(IParentAuthorizer authorizer) : IProtectionUseCase
    {
        private bool _enabled;

        public int EnableCalls { get; private set; }

        public int DisableCalls { get; private set; }

        public bool SawRemoteAuthDuringCall { get; private set; }

        public Exception? Failure { get; set; }

        public Task<ProtectionStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtectionStatus(_enabled, null, false));

        public Task<ProtectionOperationResult> EnableAsync(CancellationToken cancellationToken = default)
        {
            authorizer.EnsureAuthorized("enable protection");
            SawRemoteAuthDuringCall = authorizer.CurrentRemoteCommand is not null;
            EnableCalls++;
            if (Failure is not null)
                throw Failure;

            var changed = !_enabled;
            _enabled = true;
            return Task.FromResult(new ProtectionOperationResult(
                new ProtectionStatus(true, Start.UtcDateTime, false),
                changed,
                []));
        }

        public Task<ProtectionOperationResult> DisableAsync(CancellationToken cancellationToken = default)
        {
            authorizer.EnsureAuthorized("disable protection");
            SawRemoteAuthDuringCall = authorizer.CurrentRemoteCommand is not null;
            DisableCalls++;
            if (Failure is not null)
                throw Failure;

            var changed = _enabled;
            _enabled = false;
            return Task.FromResult(new ProtectionOperationResult(
                new ProtectionStatus(false, null, false),
                changed,
                []));
        }

        public Task<ProtectionOperationResult> EnableForScheduleAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProtectionOperationResult> DisableForExitAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProtectionOperationResult> DisableForScheduleAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProtectionOperationResult> ReconcileAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ProtectionOperationResult> ReloadRulesAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeAuditLogRepository : IAuditLogRepository
    {
        public List<AuditLog> Entries { get; } = [];

        public Task AddAsync(AuditLog auditLog, CancellationToken cancellationToken = default)
        {
            Entries.Add(auditLog);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AuditLog>> ListByTypeSinceAsync(
            AuditEventType eventType,
            DateTime fromUtc,
            int limit,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditLog>>([]);

        public Task<IReadOnlyList<AuditLog>> ListByTypeSinceAsync(
            AuditEventType eventType,
            DateTime fromUtc,
            int limit,
            DateTime? afterCreatedAtUtc,
            AuditLogId? afterId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<AuditLog>>([]);
    }

    private sealed class StubCorrelationContext : ICorrelationContext
    {
        public Guid? Current { get; } = Guid.Parse("11111111-1111-1111-1111-111111111111");

        public IDisposable BeginScope(Guid correlationId) => new NullScope();

        private sealed class NullScope : IDisposable
        {
            public void Dispose()
            {
            }
        }
    }

    private sealed class NullLogger : IAppLogger
    {
        public void Info(string category, string message) { }
        public void Warning(string category, string message) { }
        public void Error(string category, string message, Exception? exception = null) { }
    }
}
