using System.Reflection;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Infrastructure.ServiceControl;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.ServiceControl;
using EduFocus.Service.Cloud;
using EduFocus.SqliteDataAccess.Persistence;

namespace EduFocus.Service.Runtime;

/// <summary>
/// Owns protection while the UI is closed: it prepares the database, seeds the
/// built-in rules, reconciles the engine, evaluates the schedule every 30
/// seconds, runs retention and answers authenticated control commands.
/// Stopping the service keeps <c>ProtectionEnabled</c> untouched and never
/// removes the hosts section, so a stop is fail-closed; the next start
/// reconciles the engine and closes the interrupted session at its last beat.
/// </summary>
public sealed class ServiceRuntime : IAsyncDisposable
{
    private const string ServiceStoppedNote = "ServiceStopped";

    private readonly SqliteDatabaseInitializer _initializer;
    private readonly IBlockRuleSeedUseCase _seed;
    private readonly IProtectionUseCase _protection;
    private readonly IScheduleUseCase _schedule;
    private readonly IRetentionUseCase _retention;
    private readonly IStudySessionRepository _sessions;
    private readonly IAttentionEventRepository? _attentionEvents;
    private readonly IStudySessionHeartbeatUseCase _heartbeat;
    private readonly IAuditLogRepository _auditLogs;
    private readonly ICorrelationContext _correlation;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly ServiceControlServer _controlServer;
    private readonly ServiceRuntimeStatus _status;
    private readonly ServiceRuntimeOptions _options;
    private readonly IServiceCloudCoordinator? _cloudCoordinator;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _lifecycle = new(1, 1);

    private IDisposable? _correlationScope;
    private Task? _scheduleLoop;
    private Task? _retentionLoop;
    private Task? _reconcileRetryLoop;
    private string _lastScheduleWarnings = string.Empty;
    private bool _started;
    private bool _stopped;
    private bool _disposed;

    public ServiceRuntime(
        SqliteDatabaseInitializer initializer,
        IBlockRuleSeedUseCase seed,
        IProtectionUseCase protection,
        IScheduleUseCase schedule,
        IRetentionUseCase retention,
        IStudySessionRepository sessions,
        IStudySessionHeartbeatUseCase heartbeat,
        IAuditLogRepository auditLogs,
        ICorrelationContext correlation,
        IAppLogger logger,
        TimeProvider timeProvider,
        ServiceControlServer controlServer,
        ServiceRuntimeStatus status,
        ServiceRuntimeOptions options,
        IAttentionEventRepository? attentionEvents = null,
        IServiceCloudCoordinator? cloudCoordinator = null)
    {
        _initializer = initializer ?? throw new ArgumentNullException(nameof(initializer));
        _seed = seed ?? throw new ArgumentNullException(nameof(seed));
        _protection = protection ?? throw new ArgumentNullException(nameof(protection));
        _schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
        _retention = retention ?? throw new ArgumentNullException(nameof(retention));
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _attentionEvents = attentionEvents;
        _heartbeat = heartbeat ?? throw new ArgumentNullException(nameof(heartbeat));
        _auditLogs = auditLogs ?? throw new ArgumentNullException(nameof(auditLogs));
        _correlation = correlation ?? throw new ArgumentNullException(nameof(correlation));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _controlServer = controlServer ?? throw new ArgumentNullException(nameof(controlServer));
        _status = status ?? throw new ArgumentNullException(nameof(status));

        if (options is null)
            throw new ArgumentNullException(nameof(options));
        if (options.ScheduleEvaluationInterval < TimeSpan.FromSeconds(5)
            || options.ScheduleEvaluationInterval > TimeSpan.FromMinutes(10))
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "ScheduleEvaluationInterval must be between 5 seconds and 10 minutes.");
        }
        if (options.RetentionCheckInterval < TimeSpan.FromSeconds(10)
            || options.RetentionCheckInterval > TimeSpan.FromHours(1))
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "RetentionCheckInterval must be between 10 seconds and 1 hour.");
        }
        if (options.RetentionDailyHour is < 0 or > 23)
            throw new ArgumentOutOfRangeException(nameof(options), "RetentionDailyHour must be 0-23.");
        if (options.StopTimeout < TimeSpan.FromSeconds(1) || options.StopTimeout > TimeSpan.FromMinutes(1))
            throw new ArgumentOutOfRangeException(nameof(options), "StopTimeout must be between 1 and 60 seconds.");

        _options = options;
        _cloudCoordinator = cloudCoordinator;
    }

    public DateTimeOffset? StartedAtUtc => _status.StartedAtUtc;

    public bool IsRunning => _started && !_stopped;

    public ServiceHealthState Health => _status.Health;

    public string? DegradedReason => _status.DegradedReason;

    public bool IsHealthy => IsRunning && _status.Health == ServiceHealthState.Healthy;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_started)
                return;

            _correlationScope = _correlation.BeginScope(Guid.NewGuid());
            var version = typeof(ServiceRuntime).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion
                ?? typeof(ServiceRuntime).Assembly.GetName().Version?.ToString(3)
                ?? "0.0.0";

            _logger.Info(
                LogCategories.App,
                $"====== EduFocus protection service starting (v{version}, pid {Environment.ProcessId}) ======");

            try
            {
                await _initializer.InitializeAsync(cancellationToken).ConfigureAwait(false);

                try
                {
                    var seeded = await _seed.EnsureSeededAsync(cancellationToken).ConfigureAwait(false);
                    if (seeded.Changed)
                    {
                        _logger.Info(
                            LogCategories.Protection,
                            FormattableString.Invariant(
                                $"Built-in block rules v{seeded.SeedVersion} seeded: {seeded.Added} added, {seeded.Updated} updated."));
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // Existing rules stay usable; the next startup retries.
                    _logger.Error(LogCategories.Protection, "Built-in block rule seeding failed.", ex);
                }

                var reconcileResult = await _protection.ReconcileAsync(cancellationToken).ConfigureAwait(false);
                var (initialHealth, degradedReason) = ServiceRuntimeStatus.EvaluateOperation(reconcileResult);

                if (initialHealth != ServiceHealthState.Healthy)
                {
                    _logger.Warning(
                        LogCategories.Protection,
                        $"Initial protection reconcile reported {initialHealth}: {degradedReason}");
                }

                try
                {
                    var scheduleResult = await _schedule.EvaluateAsync(cancellationToken).ConfigureAwait(false);
                    if (scheduleResult.ProtectionChanged)
                    {
                        var refreshedStatus = await _protection.GetStatusAsync(cancellationToken).ConfigureAwait(false);
                        (initialHealth, degradedReason) = ServiceRuntimeStatus.EvaluateOperation(
                            new ProtectionOperationResult(refreshedStatus, scheduleResult.ProtectionChanged, scheduleResult.Warnings));
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // The schedule loop retries every 30 seconds.
                    _logger.Error(LogCategories.Protection, "Initial schedule evaluation failed.", ex);
                }

                await _controlServer.StartAsync(cancellationToken).ConfigureAwait(false);

                var startedAt = _timeProvider.GetUtcNow();
                _status.MarkStarted(startedAt, initialHealth, degradedReason);
                _started = true;

                await WriteAuditAsync(
                    AuditEventType.ProtectionServiceStarted,
                    initialHealth == ServiceHealthState.Healthy
                        ? FormattableString.Invariant(
                            $"Protection service started (version {version}, process {Environment.ProcessId}).")
                        : FormattableString.Invariant(
                            $"Protection service started in {initialHealth} state (version {version}, process {Environment.ProcessId})."),
                    startedAt.UtcDateTime,
                    cancellationToken).ConfigureAwait(false);

                if (initialHealth != ServiceHealthState.Healthy)
                {
                    await WriteAuditAsync(
                        AuditEventType.ProtectionDegraded,
                        $"Protection service health is {initialHealth}: {degradedReason}",
                        startedAt.UtcDateTime,
                        cancellationToken).ConfigureAwait(false);

                    _reconcileRetryLoop = Task.Run(() => ReconcileRetryLoopAsync(_stop.Token), CancellationToken.None);
                }

                _scheduleLoop = Task.Run(() => ScheduleLoopAsync(_stop.Token), CancellationToken.None);
                _retentionLoop = Task.Run(() => RetentionLoopAsync(_stop.Token), CancellationToken.None);
                _cloudCoordinator?.Start();

                _logger.Info(LogCategories.App, "====== EduFocus protection service started ======");
            }
            catch
            {
                _started = false;
                await SafeStopControlServerAsync(CancellationToken.None).ConfigureAwait(false);
                _correlationScope?.Dispose();
                _correlationScope = null;
                throw;
            }
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycle.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_started || _stopped)
                return;

            _stopped = true;
            _logger.Info(LogCategories.App, "EduFocus protection service is stopping.");

            _stop.Cancel();

            await SafeStopControlServerAsync(cancellationToken).ConfigureAwait(false);
            await SafeStopCloudCoordinatorAsync(cancellationToken).ConfigureAwait(false);
            await WaitForLoopsAsync(cancellationToken).ConfigureAwait(false);

            await InterruptActiveSessionAsync(cancellationToken).ConfigureAwait(false);

            await WriteAuditAsync(
                AuditEventType.ProtectionServiceStopped,
                "Protection service stopped; the persisted protection state and hosts section were kept for the next start.",
                UtcNow(),
                cancellationToken).ConfigureAwait(false);

            _logger.Info(LogCategories.App, "====== EduFocus protection service stopped ======");

            _correlationScope?.Dispose();
            _correlationScope = null;
        }
        finally
        {
            _lifecycle.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;

        try
        {
            await StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _cloudCoordinator?.Dispose();
            _stop.Dispose();
            _lifecycle.Dispose();
        }
    }

    private async Task ScheduleLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(_options.ScheduleEvaluationInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                try
                {
                    var result = await _schedule.EvaluateAsync(cancellationToken).ConfigureAwait(false);

                    var warningText = string.Join(" ", result.Warnings);
                    if (warningText != _lastScheduleWarnings)
                    {
                        if (warningText.Length > 0)
                            _logger.Warning(LogCategories.Protection, $"Schedule evaluation warnings: {warningText}");

                        _lastScheduleWarnings = warningText;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.Error(LogCategories.Protection, "Schedule evaluation failed.", ex);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task RetentionLoopAsync(CancellationToken cancellationToken)
    {
        if (_options.RunRetentionAtStartup)
            await RunRetentionAsync(cancellationToken).ConfigureAwait(false);

        DateOnly? lastScheduledDate = null;
        using var timer = new PeriodicTimer(_options.RetentionCheckInterval);

        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                var localNow = _timeProvider.GetLocalNow();

                if (localNow.Hour < _options.RetentionDailyHour)
                    continue;

                var today = DateOnly.FromDateTime(localNow.DateTime);
                if (lastScheduledDate == today)
                    continue;

                lastScheduledDate = today;
                await RunRetentionAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task RunRetentionAsync(CancellationToken cancellationToken)
    {
        try
        {
            var result = await _retention.RunOnceAsync(cancellationToken).ConfigureAwait(false);

            if (!result.Completed)
            {
                _logger.Warning(
                    LogCategories.Database,
                    $"Retention finished with issues: {string.Join(", ", result.Failures)}.");
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Database, "Daily retention failed.", ex);
        }
    }

    private async Task InterruptActiveSessionAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _heartbeat.StopAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.Error(
                LogCategories.Session,
                "Could not stop the study-session heartbeat during service stop.",
                ex);
        }

        try
        {
            var active = await _sessions.GetActiveAsync(cancellationToken).ConfigureAwait(false);
            if (active is null)
                return;

            var interruptAtUtc = UtcNow();
            bool interrupted;
            try
            {
                interrupted = await _sessions.InterruptSessionAsync(
                    active.Id,
                    ServiceStoppedNote,
                    interruptAtUtc,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Warning(
                    LogCategories.Session,
                    $"Could not add the ServiceStopped note ({ex.GetType().Name}).");
                interrupted = await _sessions.InterruptSessionAsync(active.Id, cancellationToken)
                    .ConfigureAwait(false);
            }

            if (_attentionEvents is not null)
            {
                try
                {
                    var latest = await _sessions.GetByIdAsync(active.Id, cancellationToken).ConfigureAwait(false);
                    var closeAtUtc = latest?.LastHeartbeatAtUtc ?? active.LastHeartbeatAtUtc;
                    await _attentionEvents.CloseOpenAsync(
                        active.Id,
                        closeAtUtc,
                        cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.Error(
                        LogCategories.Attention,
                        "Could not close open attention events during service stop.",
                        ex);
                }
            }

            if (interrupted)
            {
                await WriteAuditAsync(
                    AuditEventType.SessionInterrupted,
                    "Active study session interrupted because the protection service stopped.",
                    interruptAtUtc,
                    cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            _logger.Error(
                LogCategories.Session,
                "Could not interrupt the active session during service stop.",
                ex);
        }
    }

    private async Task SafeStopCloudCoordinatorAsync(CancellationToken cancellationToken)
    {
        if (_cloudCoordinator is null)
            return;

        try
        {
            await _cloudCoordinator.StopAsync(_options.StopTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.Warning(LogCategories.Cloud, "Stopping service cloud workers was cancelled by stop timeout.");
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Could not stop service cloud workers cleanly ({ex.GetType().Name}).");
        }
    }

    private async Task SafeStopControlServerAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _controlServer.StopAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.Warning(LogCategories.Protection, "Stopping the service control pipe was cancelled by stop timeout.");
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Protection,
                $"Could not stop the service control pipe ({ex.GetType().Name}).");
        }
    }

    private async Task ReconcileRetryLoopAsync(CancellationToken cancellationToken)
    {
        var backoffs = _options.ReconcileRetryBackoffs.Count > 0
            ? _options.ReconcileRetryBackoffs
            : [TimeSpan.FromSeconds(5)];
        var attempt = 0;

        try
        {
            while (!cancellationToken.IsCancellationRequested
                   && _status.Health is ServiceHealthState.ProtectionFailed or ServiceHealthState.Degraded)
            {
                var delay = backoffs[Math.Min(attempt, backoffs.Count - 1)];
                attempt++;

                await Task.Delay(delay, _timeProvider, cancellationToken).ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested)
                    break;

                if (_status.Health == ServiceHealthState.Healthy)
                    break;

                try
                {
                    var result = await _protection.ReconcileAsync(cancellationToken).ConfigureAwait(false);
                    var (health, reason) = ServiceRuntimeStatus.EvaluateOperation(result);
                    _status.UpdateHealth(health, reason);

                    if (health == ServiceHealthState.Healthy)
                    {
                        _logger.Info(
                            LogCategories.Protection,
                            "Protection engine reconcile retry succeeded; service health is now Healthy.");
                        break;
                    }

                    _logger.Warning(
                        LogCategories.Protection,
                        $"Protection engine reconcile retry #{attempt} remains {health}: {reason}");
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.Error(
                        LogCategories.Protection,
                        $"Protection engine reconcile retry #{attempt} threw unexpectedly.",
                        ex);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task WaitForLoopsAsync(CancellationToken cancellationToken)
    {
        var tasks = new List<Task>(3);
        if (_scheduleLoop is not null)
            tasks.Add(WaitForLoopAsync(_scheduleLoop, cancellationToken));
        if (_retentionLoop is not null)
            tasks.Add(WaitForLoopAsync(_retentionLoop, cancellationToken));
        if (_reconcileRetryLoop is not null)
            tasks.Add(WaitForLoopAsync(_reconcileRetryLoop, cancellationToken));

        if (tasks.Count > 0)
            await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    private async Task WaitForLoopAsync(Task loop, CancellationToken cancellationToken)
    {
        try
        {
            await loop.WaitAsync(_options.StopTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _logger.Warning(LogCategories.App, "A protection service loop did not stop in time.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger.Warning(LogCategories.App, "Waiting for a protection service loop was cancelled by stop timeout.");
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.App,
                $"A protection service loop stopped with an error ({ex.GetType().Name}).");
        }
    }

    private async Task WriteAuditAsync(
        AuditEventType eventType,
        string description,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        try
        {
            var auditLog = AuditLog.Record(
                AuditActor.System,
                eventType,
                description,
                occurredAtUtc,
                metadataJson: null,
                _correlation.Current);

            await _auditLogs.AddAsync(auditLog, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Error(
                LogCategories.Protection,
                $"Could not write audit event '{eventType}'.",
                ex);
        }
    }

    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;
}
