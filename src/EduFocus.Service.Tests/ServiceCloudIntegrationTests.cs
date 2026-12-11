using System.Collections.Concurrent;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Infrastructure.Cloud;
using EduFocus.Infrastructure.Logging;
using EduFocus.Infrastructure.ServiceControl;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.ServiceControl;
using EduFocus.Service.Cloud;
using EduFocus.Service.Composition;
using EduFocus.Service.Control;
using EduFocus.Service.Hosting;
using EduFocus.Service.NoOps;
using EduFocus.Service.Runtime;
using EduFocus.Service.Tests.TestSupport;
using EduFocus.SqliteDataAccess.Persistence;
using EduFocus.SqliteDataAccess.Repositories;
using EduFocus.UseCases.Cloud;
using EduFocus.UseCases.Protection;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace EduFocus.Service.Tests;

[Collection("service-runtime")]
public sealed class ServiceCloudIntegrationTests
{
    private static readonly Guid FamilyId = Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7");
    private static readonly Guid DesktopDeviceId = Guid.Parse("3f2504e0-4f89-41d3-9a0c-0305e82c3301");
    private static readonly Guid MobileDeviceId = Guid.Parse("8b11e02f-946c-4dc6-b4a2-8854784d1a33");
    private const string DesktopToken = "efd_service_test_token_000000000000000000000000";

    [Fact]
    public async Task ServiceComposition_builds_runtime_with_cloud_workers()
    {
        var powerNotifier = new ServicePowerNotifier();
        await using var provider = ServiceComposition.Build(powerNotifier);

        var runtime = provider.GetRequiredService<ServiceRuntime>();
        var coordinator = provider.GetRequiredService<IServiceCloudCoordinator>();
        var commandWorker = provider.GetRequiredService<CloudCommandWorker>();
        var syncWorker = provider.GetRequiredService<CloudSyncWorker>();

        runtime.Should().NotBeNull();
        coordinator.Should().NotBeNull();
        commandWorker.Should().NotBeNull();
        syncWorker.Should().NotBeNull();
    }

    [Fact]
    public async Task Headless_service_polls_executes_and_syncs_remote_commands_without_wpf_ui()
    {
        await using var temp = new TempDatabase();
        await using var harness = await HeadlessServiceCloudHarness.CreateAsync(temp, seedLinked: true);

        await harness.Runtime.StartAsync();

        var enableCommandId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        harness.SyncPort.EnqueueCommand(new CloudRemoteCommand(
            enableCommandId,
            DesktopDeviceId,
            MobileDeviceId,
            CloudRemoteCommandKind.EnableProtection,
            now,
            now.AddMinutes(5),
            now));

        var enableResult = await harness.SyncPort.WaitForCommandResultAsync(enableCommandId, TimeSpan.FromSeconds(8));
        enableResult.Status.Should().Be(CloudRemoteCommandOutcome.Succeeded);
        enableResult.Code.Should().Be("ok");

        harness.Engine.ApplyCalls.Should().BeGreaterThanOrEqualTo(1);
        var settingsAfterEnable = await harness.SettingsRepository.GetAsync();
        settingsAfterEnable!.ProtectionEnabled.Should().BeTrue();
        settingsAfterEnable.ProtectionSource.Should().Be(ProtectionSource.Remote);

        await harness.SyncPort.WaitForEventAsync(
            e => e.Type == CloudEventTypes.ProtectionState
                && e.Payload.GetProperty("enabled").GetBoolean(),
            TimeSpan.FromSeconds(8));

        var client = harness.CreateClient();
        var (statusAfterEnable, infoAfterEnable) = await client.GetStatusWithServiceInfoAsync();
        statusAfterEnable.IsEnabled.Should().BeTrue();
        infoAfterEnable.Should().NotBeNull();
        infoAfterEnable!.LastRemoteCommandId.Should().Be(enableCommandId);
        infoAfterEnable.LastRemoteCommandEnabled.Should().BeTrue();
        infoAfterEnable.LastRemoteCommandAtUtc.Should().NotBeNull();

        var disableCommandId = Guid.NewGuid();
        var disableNow = DateTimeOffset.UtcNow;
        harness.SyncPort.EnqueueCommand(new CloudRemoteCommand(
            disableCommandId,
            DesktopDeviceId,
            MobileDeviceId,
            CloudRemoteCommandKind.DisableProtection,
            disableNow,
            disableNow.AddMinutes(5),
            disableNow));

        var disableResult = await harness.SyncPort.WaitForCommandResultAsync(disableCommandId, TimeSpan.FromSeconds(8));
        disableResult.Status.Should().Be(CloudRemoteCommandOutcome.Succeeded);
        disableResult.Code.Should().Be("ok");

        harness.Engine.RemoveCalls.Should().BeGreaterThanOrEqualTo(1);
        var settingsAfterDisable = await harness.SettingsRepository.GetAsync();
        settingsAfterDisable!.ProtectionEnabled.Should().BeFalse();

        await harness.SyncPort.WaitForEventAsync(
            e => e.Type == CloudEventTypes.ProtectionOff
                && e.Payload.GetProperty("source").GetString() == "remote",
            TimeSpan.FromSeconds(8));
        await harness.SyncPort.WaitForEventAsync(
            e => e.Type == CloudEventTypes.ProtectionState
                && !e.Payload.GetProperty("enabled").GetBoolean(),
            TimeSpan.FromSeconds(8));

        var (_, infoAfterDisable) = await client.GetStatusWithServiceInfoAsync();
        infoAfterDisable!.LastRemoteCommandId.Should().Be(disableCommandId);
        infoAfterDisable.LastRemoteCommandEnabled.Should().BeFalse();

        var executedEnable = await harness.ExecutedCommandRepository.GetAsync(enableCommandId);
        var executedDisable = await harness.ExecutedCommandRepository.GetAsync(disableCommandId);
        executedEnable.Should().NotBeNull();
        executedDisable.Should().NotBeNull();

        await harness.Runtime.StopAsync();
    }

    [Fact]
    public async Task WakeCloud_pipe_command_wakes_service_immediately_after_pairing_completes()
    {
        await using var temp = new TempDatabase();
        await using var harness = await HeadlessServiceCloudHarness.CreateAsync(temp, seedLinked: false);

        await harness.Runtime.StartAsync();

        // Simulate pairing completing in SQLite while the service was idling unlinked.
        await harness.SeedLinkedAsync();

        var client = harness.CreateClient();
        await client.WakeCloudAsync();

        // Service immediately wakes up, publishes protection_state, and begins polling commands.
        await harness.SyncPort.WaitForEventAsync(
            e => e.Type == CloudEventTypes.ProtectionState,
            TimeSpan.FromSeconds(8));

        var commandId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        harness.SyncPort.EnqueueCommand(new CloudRemoteCommand(
            commandId,
            DesktopDeviceId,
            MobileDeviceId,
            CloudRemoteCommandKind.EnableProtection,
            now,
            now.AddMinutes(5),
            now));

        var commandResult = await harness.SyncPort.WaitForCommandResultAsync(commandId, TimeSpan.FromSeconds(8));
        commandResult.Status.Should().Be(CloudRemoteCommandOutcome.Succeeded);

        await harness.Runtime.StopAsync();
    }

    private sealed class HeadlessServiceCloudHarness : IAsyncDisposable
    {
        private HeadlessServiceCloudHarness(
            TempDatabase temp,
            SqliteDbContextFactory contextFactory,
            SqliteAppSettingsRepository settingsRepository,
            SqliteCloudLinkRepository linkRepository,
            SqliteCloudExecutedCommandRepository executedCommandRepository,
            InMemoryEngine engine,
            InMemoryCloudSyncPort syncPort,
            ServiceControlServer server,
            ServiceRuntime runtime,
            string pipeName)
        {
            Temp = temp;
            ContextFactory = contextFactory;
            SettingsRepository = settingsRepository;
            LinkRepository = linkRepository;
            ExecutedCommandRepository = executedCommandRepository;
            Engine = engine;
            SyncPort = syncPort;
            Server = server;
            Runtime = runtime;
            PipeName = pipeName;
        }

        public TempDatabase Temp { get; }
        public SqliteDbContextFactory ContextFactory { get; }
        public SqliteAppSettingsRepository SettingsRepository { get; }
        public SqliteCloudLinkRepository LinkRepository { get; }
        public SqliteCloudExecutedCommandRepository ExecutedCommandRepository { get; }
        public InMemoryEngine Engine { get; }
        public InMemoryCloudSyncPort SyncPort { get; }
        public ServiceControlServer Server { get; }
        public ServiceRuntime Runtime { get; }
        public string PipeName { get; }

        public static async Task<HeadlessServiceCloudHarness> CreateAsync(TempDatabase temp, bool seedLinked)
        {
            var logger = new RecordingLogger();
            var initializer = temp.CreateInitializer(logger);
            await initializer.InitializeAsync();

            var contextFactory = new SqliteDbContextFactory(temp.Options, temp.KeyStore);
            var settingsRepo = new SqliteAppSettingsRepository(contextFactory);
            var sessionsRepo = new SqliteStudySessionRepository(contextFactory);
            var scheduleRepo = new SqliteScheduleWindowRepository(contextFactory);
            var attentionRepo = new SqliteAttentionEventRepository(contextFactory);
            var samplesRepo = new SqliteActivitySampleRepository(contextFactory);
            var blockedRepo = new SqliteBlockedAttemptRepository(contextFactory);
            var auditRepo = new SqliteAuditLogRepository(contextFactory);
            var linkRepo = new SqliteCloudLinkRepository(contextFactory);
            var outboxRepo = new SqliteCloudOutboxRepository(contextFactory);
            var executedRepo = new SqliteCloudExecutedCommandRepository(contextFactory);

            var nowUtc = DateTime.UtcNow;
            var settings = AppSettings.CreateDefault(nowUtc);
            settings.RecordPrivacyConsent(nowUtc);
            settings.CompleteOnboarding(nowUtc);
            await settingsRepo.AddAsync(settings);

            var engine = new InMemoryEngine();
            var syncPort = new InMemoryCloudSyncPort();
            var correlation = new CorrelationContext();
            var authorizer = new ServiceRequestAuthorizer();
            var status = new ServiceRuntimeStatus();
            var timeProvider = TimeProvider.System;

            var syncWorker = new CloudSyncWorker(
                linkRepo,
                outboxRepo,
                syncPort,
                auditRepo,
                correlation,
                logger,
                timeProvider,
                allowInsecureDevelopmentEndpoints: true);
            var outboxService = new CloudOutboxService(
                outboxRepo,
                syncWorker,
                logger,
                timeProvider);
            var eventSink = new CloudEventSink(linkRepo, outboxService, logger);
            var dailySummaryProducer = new CloudDailySummaryProducer(sessionsRepo, eventSink, logger, timeProvider);
            var protectionStateProducer = new CloudProtectionStateProducer(settingsRepo, eventSink, logger, timeProvider);
            var sessionReportProducer = new CloudSessionActivityReportProducer(
                sessionsRepo,
                samplesRepo,
                outboxRepo,
                linkRepo,
                eventSink,
                logger,
                timeProvider);
            var securityAlertProducer = new CloudSecurityAlertProducer(
                auditRepo,
                linkRepo,
                outboxRepo,
                eventSink,
                logger,
                timeProvider);
            var blockedAttemptProducer = new CloudBlockedAttemptProducer(
                blockedRepo,
                eventSink,
                logger,
                timeProvider);

            var heartbeat = new FakeStudySessionHeartbeatUseCase();
            var innerProtection = new ProtectionService(
                settingsRepo,
                sessionsRepo,
                scheduleRepo,
                attentionRepo,
                engine,
                heartbeat,
                new NullActivityUseCase(),
                new NullAttentionPipelineUseCase(),
                new NullAttentionMonitorUseCase(),
                authorizer,
                auditRepo,
                correlation,
                logger,
                timeProvider);
            var decoratedProtection = new CloudEventProtectionDecorator(
                innerProtection,
                dailySummaryProducer,
                eventSink,
                logger,
                timeProvider,
                sessionReportProducer,
                sessionsRepo,
                protectionStateProducer,
                authorizer);

            var commandWorker = new CloudCommandWorker(
                linkRepo,
                executedRepo,
                syncPort,
                decoratedProtection,
                authorizer,
                new MonotonicClock(),
                auditRepo,
                correlation,
                logger,
                timeProvider,
                waitSeconds: 1,
                allowInsecureDevelopmentEndpoints: true,
                onRemoteCommandExecuted: (commandId, result, enabled) =>
                {
                    var (health, reason) = ServiceRuntimeStatus.EvaluateOperation(result);
                    status.UpdateHealth(health, reason);
                    status.RecordRemoteCommand(commandId, enabled, timeProvider.GetUtcNow());
                });

            var cloudCoordinator = new ServiceCloudCoordinator(
                syncWorker,
                commandWorker,
                dailySummaryProducer,
                securityAlertProducer,
                blockedAttemptProducer,
                sessionReportProducer,
                protectionStateProducer,
                decoratedProtection,
                logger,
                timeProvider);

            var pipeName = $"EduFocus.CloudServiceTest.{Guid.NewGuid():N}";
            var handler = new ServiceCommandHandler(
                decoratedProtection,
                authorizer,
                status,
                timeProvider,
                logger,
                wakeCloud: cloudCoordinator.Wake);
            var server = new ServiceControlServer(
                new ServiceControlServerOptions
                {
                    PipeName = pipeName,
                    AllowCurrentUser = true,
                    RequestTimeout = TimeSpan.FromSeconds(5),
                },
                handler,
                new AllowAllPipeVerifier(),
                logger);

            var runtime = new ServiceRuntime(
                initializer,
                new FakeBlockRuleSeedUseCase(),
                decoratedProtection,
                new FakeScheduleUseCase(),
                new FakeRetentionUseCase(),
                sessionsRepo,
                heartbeat,
                auditRepo,
                correlation,
                logger,
                timeProvider,
                server,
                status,
                new ServiceRuntimeOptions
                {
                    RunRetentionAtStartup = false,
                    ScheduleEvaluationInterval = TimeSpan.FromSeconds(30),
                    RetentionCheckInterval = TimeSpan.FromMinutes(1),
                    StopTimeout = TimeSpan.FromSeconds(5),
                },
                attentionRepo,
                cloudCoordinator);

            var harness = new HeadlessServiceCloudHarness(
                temp,
                contextFactory,
                settingsRepo,
                linkRepo,
                executedRepo,
                engine,
                syncPort,
                server,
                runtime,
                pipeName);

            if (seedLinked)
                await harness.SeedLinkedAsync();

            return harness;
        }

        public async Task SeedLinkedAsync()
        {
            var now = DateTime.UtcNow;
            var link = CloudLink.CreateDefault(now);
            link.RecordConsent(now);
            link.BeginPairing(
                "https://cloud.example.com",
                Guid.NewGuid(),
                "ABCD2345",
                DesktopToken,
                now.AddMinutes(10),
                now);
            link.CompletePairing(FamilyId, DesktopDeviceId, now, now);
            await LinkRepository.AddAsync(link);
        }

        public ServiceControlClient CreateClient() =>
            new(new ServiceControlClientOptions
            {
                PipeName = PipeName,
                ConnectTimeout = TimeSpan.FromSeconds(5),
                RequestTimeout = TimeSpan.FromSeconds(5),
                RequireParentAuthorization = false,
            });

        public async ValueTask DisposeAsync()
        {
            await Runtime.DisposeAsync();
            await Server.DisposeAsync();
        }
    }

    private sealed class InMemoryEngine : IProtectionEnginePort
    {
        private bool _active;

        public bool? IsActive => _active;
        public int ApplyCalls { get; private set; }
        public int RemoveCalls { get; private set; }

        public Task<IReadOnlyList<string>> ApplyAsync(CancellationToken cancellationToken = default)
        {
            ApplyCalls++;
            _active = true;
            return Task.FromResult<IReadOnlyList<string>>([]);
        }

        public Task<IReadOnlyList<string>> RemoveAsync(CancellationToken cancellationToken = default)
        {
            RemoveCalls++;
            _active = false;
            return Task.FromResult<IReadOnlyList<string>>([]);
        }

        public Task<IReadOnlyList<string>> ReconcileAsync(
            bool shouldBeActive,
            CancellationToken cancellationToken = default)
        {
            _active = shouldBeActive;
            return Task.FromResult<IReadOnlyList<string>>([]);
        }
    }

    private sealed class MonotonicClock : IMonotonicClockPort
    {
        public TimeSpan GetTickCount() => TimeSpan.FromMilliseconds(Environment.TickCount64);
    }

    private sealed class AllowAllPipeVerifier : IPipeClientVerifier
    {
        public bool IsAllowed(System.IO.Pipes.NamedPipeServerStream pipe, out string reason)
        {
            reason = string.Empty;
            return true;
        }
    }

    private sealed class InMemoryCloudSyncPort : ICloudSyncPort
    {
        private readonly ConcurrentQueue<CloudRemoteCommand> _commands = new();
        private readonly SemaphoreSlim _commandSignal = new(0, int.MaxValue);
        private readonly ConcurrentDictionary<Guid, TaskCompletionSource<CloudRemoteCommandResult>> _results = new();
        private readonly ConcurrentQueue<CloudSyncEvent> _events = new();
        private readonly SemaphoreSlim _eventSignal = new(0, int.MaxValue);

        public void EnqueueCommand(CloudRemoteCommand command)
        {
            _commands.Enqueue(command);
            _commandSignal.Release();
        }

        public async Task<CloudRemoteCommandResult> WaitForCommandResultAsync(Guid commandId, TimeSpan timeout)
        {
            var tcs = _results.GetOrAdd(
                commandId,
                _ => new TaskCompletionSource<CloudRemoteCommandResult>(TaskCreationOptions.RunContinuationsAsynchronously));
            return await tcs.Task.WaitAsync(timeout);
        }

        public async Task<CloudSyncEvent> WaitForEventAsync(Func<CloudSyncEvent, bool> predicate, TimeSpan timeout)
        {
            using var cts = new CancellationTokenSource(timeout);
            while (true)
            {
                foreach (var evt in _events)
                {
                    if (predicate(evt))
                        return evt;
                }

                await _eventSignal.WaitAsync(cts.Token);
            }
        }

        public async Task<CloudRemoteCommand?> PollPendingCommandAsync(
            Uri cloudBaseUrl,
            string desktopToken,
            int waitSeconds,
            CancellationToken cancellationToken = default)
        {
            if (_commands.TryDequeue(out var ready))
                return ready;

            var wait = TimeSpan.FromMilliseconds(Math.Max(50, waitSeconds * 150));
            if (await _commandSignal.WaitAsync(wait, cancellationToken) && _commands.TryDequeue(out var next))
                return next;

            return null;
        }

        public Task ReportCommandResultAsync(
            Uri cloudBaseUrl,
            string desktopToken,
            Guid commandId,
            CloudRemoteCommandResult result,
            CancellationToken cancellationToken = default)
        {
            var tcs = _results.GetOrAdd(
                commandId,
                _ => new TaskCompletionSource<CloudRemoteCommandResult>(TaskCreationOptions.RunContinuationsAsynchronously));
            tcs.TrySetResult(result);
            return Task.CompletedTask;
        }

        public Task<CloudSyncBatchResult> SendEventsAsync(
            Uri cloudBaseUrl,
            string desktopToken,
            IReadOnlyList<CloudSyncEvent> events,
            CancellationToken cancellationToken = default)
        {
            var results = new List<CloudSyncEventResult>(events.Count);
            foreach (var evt in events)
            {
                _events.Enqueue(evt);
                results.Add(new CloudSyncEventResult(evt.ClientEventId, CloudEventOutcome.Applied, null, null));
            }

            if (events.Count > 0)
                _eventSignal.Release(events.Count);

            return Task.FromResult(new CloudSyncBatchResult(results, DateTimeOffset.UtcNow));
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

        public Task RevokeDeviceAsync(
            Uri cloudBaseUrl,
            string desktopToken,
            Guid deviceId,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task DeleteFamilyAsync(
            Uri cloudBaseUrl,
            string desktopToken,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
