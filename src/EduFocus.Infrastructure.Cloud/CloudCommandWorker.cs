using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.Protection;
using EduFocus.Ports.Security;
using EduFocus.Ports.ServiceControl;

namespace EduFocus.Infrastructure.Cloud;

public enum CloudCommandStepStatus
{
    Unlinked,
    PausedForAuth,
    NoCommand,
    Executed,
    DuplicateAcked,
    RejectedOrExpired,
    Backoff,
}

public sealed record CloudCommandStepResult(
    CloudCommandStepStatus Status,
    TimeSpan NextDelay);

/// <summary>
/// Long-polls <c>GET /v1/commands/pending</c> while the cloud link is enabled and
/// paired (#148), validates device target and TTL with a monotonic clock floor,
/// enforces local idempotency through <see cref="ICloudExecutedCommandRepository"/>,
/// executes Enable/Disable inside a scoped remote authorization context, and reports
/// the outcome back to the cloud.
/// </summary>
public sealed class CloudCommandWorker : IDisposable
{
    public const int DefaultWaitSeconds = 25;
    public const string RePairMessage = "Cần ghép nối lại";

    public static readonly IReadOnlyList<TimeSpan> ErrorBackoffs =
    [
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
    ];

    public static readonly TimeSpan IdleUnlinkedDelay = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan DefaultRateLimitDelay = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MaxRateLimitDelay = TimeSpan.FromMinutes(60);
    public static readonly TimeSpan ExecutedCommandRetention = TimeSpan.FromDays(30);

    private static readonly TimeSpan[] ResultRetryDelays =
    [
        TimeSpan.FromSeconds(1),
        TimeSpan.FromSeconds(2),
    ];

    private readonly ICloudLinkRepository _links;
    private readonly ICloudExecutedCommandRepository _executedCommands;
    private readonly ICloudSyncPort _sync;
    private readonly IProtectionUseCase _protection;
    private readonly IParentAuthorizer _authorizer;
    private readonly IMonotonicClockPort _monotonic;
    private readonly IAuditLogRepository _auditLogs;
    private readonly ICorrelationContext _correlation;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly Action<ProtectionOperationResult, bool>? _onRemoteCommandApplied;
    private readonly Action<Guid, ProtectionOperationResult, bool>? _onRemoteCommandExecuted;
    private readonly ILiveSnapshotCommandExecutor? _snapshotExecutor;
    private readonly CloudCommandPollFilter _pollFilter;
    private readonly Func<CloudCommandPollFilter>? _pollFilterResolver;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly int _waitSeconds;
    private readonly bool _allowInsecureDevelopmentEndpoints;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _signal = new(0, 1);
    private readonly object _lifecycleLock = new();

    private CancellationTokenSource? _cts;
    private CancellationTokenSource? _inFlightPollCts;
    private CloudCommandPollFilter _inFlightPollFilter;
    private Task? _loop;
    private bool _stopped;
    private bool _disposed;
    private int _consecutiveErrors;
    private DateTime? _authFailedAtUtc;
    private DateTime? _lastAuditFailureAtUtc;
    private DateTime? _lastTrimAtUtc;
    private DateTimeOffset _baselineUtc;
    private TimeSpan _baselineTick;

    public CloudCommandWorker(
        ICloudLinkRepository links,
        ICloudExecutedCommandRepository executedCommands,
        ICloudSyncPort sync,
        IProtectionUseCase protection,
        IParentAuthorizer authorizer,
        IMonotonicClockPort monotonic,
        IAuditLogRepository auditLogs,
        ICorrelationContext correlation,
        IAppLogger logger,
        TimeProvider timeProvider,
        Action<ProtectionOperationResult, bool>? onRemoteCommandApplied = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        int waitSeconds = DefaultWaitSeconds,
        bool? allowInsecureDevelopmentEndpoints = null,
        Action<Guid, ProtectionOperationResult, bool>? onRemoteCommandExecuted = null,
        ILiveSnapshotCommandExecutor? snapshotExecutor = null,
        CloudCommandPollFilter pollFilter = CloudCommandPollFilter.All,
        Func<CloudCommandPollFilter>? pollFilterResolver = null)
    {
        _links = links ?? throw new ArgumentNullException(nameof(links));
        _executedCommands = executedCommands ?? throw new ArgumentNullException(nameof(executedCommands));
        _sync = sync ?? throw new ArgumentNullException(nameof(sync));
        _protection = protection ?? throw new ArgumentNullException(nameof(protection));
        _authorizer = authorizer ?? throw new ArgumentNullException(nameof(authorizer));
        _monotonic = monotonic ?? throw new ArgumentNullException(nameof(monotonic));
        _auditLogs = auditLogs ?? throw new ArgumentNullException(nameof(auditLogs));
        _correlation = correlation ?? throw new ArgumentNullException(nameof(correlation));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _onRemoteCommandApplied = onRemoteCommandApplied;
        _onRemoteCommandExecuted = onRemoteCommandExecuted;
        _snapshotExecutor = snapshotExecutor;
        _pollFilter = pollFilter;
        _pollFilterResolver = pollFilterResolver;
        _delay = delay ?? Task.Delay;
        _waitSeconds = Math.Clamp(waitSeconds, 0, 25);
        _allowInsecureDevelopmentEndpoints = allowInsecureDevelopmentEndpoints ??
#if DEBUG
            true;
#else
            false;
#endif
        _baselineUtc = _timeProvider.GetUtcNow();
        _baselineTick = _monotonic.GetTickCount();
    }

    public void Start()
    {
        lock (_lifecycleLock)
        {
            if (_disposed || _stopped || _loop is not null)
                return;

            var loopCts = new CancellationTokenSource();
            _cts = loopCts;
            _loop = Task.Run(() => RunLoopAsync(loopCts), CancellationToken.None);
        }
    }

    /// <summary>
    /// Cancels any in-flight command long-poll and waits up to <paramref name="timeout"/>
    /// for the worker loop to exit so no remote command can toggle protection during shutdown (#166).
    /// </summary>
    public async Task StopAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        CancellationTokenSource? cts;
        Task? loopTask;
        lock (_lifecycleLock)
        {
            _stopped = true;
            cts = _cts;
            loopTask = _loop;
            _cts = null;
            _loop = null;
        }

        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        WakeSignalBestEffort();

        if (loopTask is null || timeout <= TimeSpan.Zero)
            return;

        using var budgetCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        budgetCts.CancelAfter(timeout);
        try
        {
            await loopTask.WaitAsync(budgetCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Cloud command worker loop faulted during stop ({ex.GetType().Name}).");
        }
    }

    public void NotifyLinkChanged()
    {
        if (_disposed || _stopped)
            return;

        CancellationTokenSource? toCancel;
        lock (_lifecycleLock)
        {
            toCancel = _inFlightPollCts;
        }

        if (toCancel is not null)
        {
            try
            {
                toCancel.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        WakeSignalBestEffort();
    }

    public void RefreshPollFilterIfChanged()
    {
        if (_disposed || _stopped || _pollFilterResolver is null)
            return;

        CloudCommandPollFilter desired;
        try
        {
            desired = _pollFilterResolver();
        }
        catch
        {
            return;
        }

        CancellationTokenSource? toCancel = null;
        lock (_lifecycleLock)
        {
            if (_inFlightPollCts is not null && _inFlightPollFilter != desired)
            {
                toCancel = _inFlightPollCts;
            }
        }

        if (toCancel is not null)
        {
            try
            {
                toCancel.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private void WakeSignalBestEffort()
    {
        try
        {
            if (_signal.CurrentCount == 0)
                _signal.Release();
        }
        catch (SemaphoreFullException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    public async Task<CloudCommandStepResult> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        if (_stopped || _disposed)
            return new CloudCommandStepResult(CloudCommandStepStatus.Unlinked, IdleUnlinkedDelay);

        if (!await _gate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
            return new CloudCommandStepResult(CloudCommandStepStatus.NoCommand, TimeSpan.Zero);

        try
        {
            await TrimExecutedCommandsIfDueAsync(cancellationToken).ConfigureAwait(false);

            var link = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
            if (link is null
                || !link.IsEnabled
                || !link.IsLinked
                || string.IsNullOrEmpty(link.DesktopToken)
                || link.DesktopDeviceId is null)
            {
                _consecutiveErrors = 0;
                return new CloudCommandStepResult(CloudCommandStepStatus.Unlinked, IdleUnlinkedDelay);
            }

            if (_authFailedAtUtc is { } pausedAt && link.UpdatedAtUtc <= pausedAt)
            {
                return new CloudCommandStepResult(CloudCommandStepStatus.PausedForAuth, IdleUnlinkedDelay);
            }

            if (!Uri.TryCreate(link.CloudBaseUrl, UriKind.Absolute, out var baseUrl)
                || !string.IsNullOrEmpty(baseUrl.UserInfo)
                || !CloudSyncClient.IsAllowedCloudEndpoint(baseUrl, _allowInsecureDevelopmentEndpoints))
            {
                return new CloudCommandStepResult(CloudCommandStepStatus.Unlinked, IdleUnlinkedDelay);
            }

            var activeFilter = _pollFilterResolver?.Invoke() ?? _pollFilter;
            if (activeFilter == CloudCommandPollFilter.Paused)
            {
                return new CloudCommandStepResult(CloudCommandStepStatus.NoCommand, IdleUnlinkedDelay);
            }

            using var pollCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            lock (_lifecycleLock)
            {
                _inFlightPollCts = pollCts;
                _inFlightPollFilter = activeFilter;
            }

            CloudRemoteCommand? command;
            try
            {
                command = await _sync
                    .PollPendingCommandAsync(baseUrl, link.DesktopToken, _waitSeconds, activeFilter, pollCts.Token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException) when (pollCts.IsCancellationRequested)
            {
                return new CloudCommandStepResult(CloudCommandStepStatus.NoCommand, TimeSpan.Zero);
            }
            catch (CloudSyncException ex)
            {
                return await HandlePollFailureAsync(link, ex, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                lock (_lifecycleLock)
                {
                    if (ReferenceEquals(_inFlightPollCts, pollCts))
                        _inFlightPollCts = null;
                }
            }

            _consecutiveErrors = 0;
            if (command is null)
            {
                return new CloudCommandStepResult(CloudCommandStepStatus.NoCommand, TimeSpan.Zero);
            }

            if (command.ServerTimeUtc is { } serverTime)
            {
                UpdateClockBaseline(serverTime);
            }

            var status = await ProcessCommandAsync(link, baseUrl, command, cancellationToken)
                .ConfigureAwait(false);
            return new CloudCommandStepResult(status, TimeSpan.Zero);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        CancellationTokenSource? cts;
        Task? loopTask;
        lock (_lifecycleLock)
        {
            if (_disposed)
                return;

            _disposed = true;
            _stopped = true;
            cts = _cts;
            loopTask = _loop;
            _cts = null;
            _loop = null;
        }

        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }

            if (loopTask is null)
            {
                try
                {
                    cts.Dispose();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }

        WakeSignalBestEffort();
    }

    private async Task RunLoopAsync(CancellationTokenSource loopCts)
    {
        var cancellationToken = loopCts.Token;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    var step = await RunOnceAsync(cancellationToken).ConfigureAwait(false);
                    if (step.NextDelay > TimeSpan.Zero)
                    {
                        if (step.Status is CloudCommandStepStatus.Unlinked or CloudCommandStepStatus.PausedForAuth)
                        {
                            await _signal.WaitAsync(step.NextDelay, cancellationToken).ConfigureAwait(false);
                        }
                        else
                        {
                            await _delay(step.NextDelay, cancellationToken).ConfigureAwait(false);
                        }
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.Warning(
                        LogCategories.Cloud,
                        $"Cloud command worker loop encountered an unexpected error ({ex.GetType().Name}).");
                    try
                    {
                        await _delay(ErrorBackoffs[0], cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        }
        finally
        {
            try
            {
                loopCts.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private async Task<CloudCommandStepResult> HandlePollFailureAsync(
        CloudLink link,
        CloudSyncException exception,
        CancellationToken cancellationToken)
    {
        var now = UtcNow(link);

        if (exception.Code == CloudErrorCodes.Unauthorized || exception.StatusCode is 401 or 403)
        {
            await _links
                .TryRecordErrorAsync(link.DesktopToken!, RePairMessage, now, cancellationToken)
                .ConfigureAwait(false);
            _authFailedAtUtc = now;

            await AuditAuthFailureOnceAsync(exception.Code, now, cancellationToken)
                .ConfigureAwait(false);
            _logger.Warning(
                LogCategories.Cloud,
                "Cloud command worker stopped: device token was rejected; re-pairing is required.");
            return new CloudCommandStepResult(CloudCommandStepStatus.PausedForAuth, IdleUnlinkedDelay);
        }

        if (exception.Code == CloudErrorCodes.RateLimited || exception.StatusCode == 429)
        {
            var delay = exception.RetryAfter is { } retryAfter && retryAfter > TimeSpan.Zero
                ? retryAfter
                : DefaultRateLimitDelay;
            if (delay > MaxRateLimitDelay)
                delay = MaxRateLimitDelay;

            _logger.Warning(
                LogCategories.Cloud,
                $"Cloud command poll rate limited; waiting {delay.TotalSeconds:0} second(s).");
            return new CloudCommandStepResult(CloudCommandStepStatus.Backoff, delay);
        }

        _consecutiveErrors++;
        var index = Math.Min(_consecutiveErrors - 1, ErrorBackoffs.Count - 1);
        var backoff = ErrorBackoffs[index];

        _logger.Warning(
            LogCategories.Cloud,
            $"Cloud command poll failed ('{exception.Code}'); backing off {backoff.TotalSeconds:0} second(s).");
        return new CloudCommandStepResult(CloudCommandStepStatus.Backoff, backoff);
    }

    private async Task<CloudCommandStepStatus> ProcessCommandAsync(
        CloudLink link,
        Uri baseUrl,
        CloudRemoteCommand command,
        CancellationToken cancellationToken)
    {
        if (command.Id == Guid.Empty)
            return CloudCommandStepStatus.RejectedOrExpired;

        using var scope = _correlation.BeginScope(command.Id);

        var existing = await _executedCommands
            .GetAsync(command.Id, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
        {
            await ReportResultWithRetryAsync(
                    baseUrl,
                    link.DesktopToken!,
                    command.Id,
                    MapStoredResult(existing),
                    cancellationToken)
                .ConfigureAwait(false);
            return CloudCommandStepStatus.DuplicateAcked;
        }

        if (command.TargetDeviceId != link.DesktopDeviceId
            || command.RequestedByDeviceId == Guid.Empty
            || !Enum.IsDefined(command.Kind))
        {
            var invalidOutcome = new CloudRemoteCommandResult(
                CloudRemoteCommandOutcome.Failed,
                "invalid_command");
            await PersistExecutionAsync(command.Id, command.Kind, invalidOutcome).ConfigureAwait(false);
            await ReportResultWithRetryAsync(
                    baseUrl,
                    link.DesktopToken!,
                    command.Id,
                    invalidOutcome,
                    cancellationToken)
                .ConfigureAwait(false);
            return CloudCommandStepStatus.RejectedOrExpired;
        }

        if (IsExpired(command))
        {
            var expiredOutcome = new CloudRemoteCommandResult(
                CloudRemoteCommandOutcome.Expired,
                "expired");
            await PersistExecutionAsync(command.Id, command.Kind, expiredOutcome).ConfigureAwait(false);
            await ReportResultWithRetryAsync(
                    baseUrl,
                    link.DesktopToken!,
                    command.Id,
                    expiredOutcome,
                    cancellationToken)
                .ConfigureAwait(false);
            return CloudCommandStepStatus.RejectedOrExpired;
        }

        if (command.Kind == CloudRemoteCommandKind.CaptureSnapshot)
        {
            CloudRemoteCommandResult snapshotResult;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_stopped || _disposed)
                    throw new OperationCanceledException(cancellationToken);

                snapshotResult = _snapshotExecutor is null
                    ? new CloudRemoteCommandResult(
                        CloudRemoteCommandOutcome.Failed,
                        "snapshot_unsupported",
                        "Phiên tương tác của học sinh chưa mở trên máy tính.")
                    : await _snapshotExecutor
                        .ExecuteAsync(link, baseUrl, command, cancellationToken)
                        .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Warning(
                    LogCategories.Cloud,
                    $"Remote live snapshot command '{command.Id:D}' failed ({ex.GetType().Name}).");
                snapshotResult = new CloudRemoteCommandResult(
                    CloudRemoteCommandOutcome.Failed,
                    "capture_failed");
            }

            await PersistExecutionAsync(command.Id, command.Kind, snapshotResult).ConfigureAwait(false);
            await ReportResultWithRetryAsync(
                    baseUrl,
                    link.DesktopToken!,
                    command.Id,
                    snapshotResult,
                    cancellationToken)
                .ConfigureAwait(false);
            return CloudCommandStepStatus.Executed;
        }

        CloudRemoteCommandResult executionResult;
        ProtectionOperationResult? operationResult = null;
        var enableRequested = command.Kind == CloudRemoteCommandKind.EnableProtection;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_stopped || _disposed)
                throw new OperationCanceledException(cancellationToken);

            using var authScope = _authorizer.BeginRemoteCommand(command.Id, command.RequestedByDeviceId);
            operationResult = enableRequested
                ? await _protection.EnableAsync(cancellationToken).ConfigureAwait(false)
                : await _protection.DisableAsync(cancellationToken).ConfigureAwait(false);

            executionResult = new CloudRemoteCommandResult(
                CloudRemoteCommandOutcome.Succeeded,
                "ok");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var code = ClassifyExecutionError(ex);
            _logger.Warning(
                LogCategories.Protection,
                $"Remote protection command '{command.Id:D}' failed with code '{code}' ({ex.GetType().Name}).");
            executionResult = new CloudRemoteCommandResult(
                CloudRemoteCommandOutcome.Failed,
                code);
        }

        // Persist idempotency before acknowledging to the cloud so a crash or network
        // failure during /result reporting never causes a second execution.
        await PersistExecutionAsync(command.Id, command.Kind, executionResult).ConfigureAwait(false);

        if (executionResult.Status == CloudRemoteCommandOutcome.Succeeded && operationResult is not null)
        {
            NotifyUiBestEffort(command.Id, operationResult, enableRequested);
        }

        await ReportResultWithRetryAsync(
                baseUrl,
                link.DesktopToken!,
                command.Id,
                executionResult,
                cancellationToken)
            .ConfigureAwait(false);

        return CloudCommandStepStatus.Executed;
    }

    private async Task PersistExecutionAsync(
        Guid commandId,
        CloudRemoteCommandKind kind,
        CloudRemoteCommandResult result)
    {
        try
        {
            var record = CloudExecutedCommand.Create(
                commandId,
                WireKind(kind),
                WireOutcome(result.Status),
                result.Code,
                UtcNow());
            await _executedCommands.AddAsync(record, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Could not persist executed remote command record ({ex.GetType().Name}).");
        }
    }

    private async Task ReportResultWithRetryAsync(
        Uri baseUrl,
        string desktopToken,
        Guid commandId,
        CloudRemoteCommandResult result,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt <= ResultRetryDelays.Length; attempt++)
        {
            try
            {
                await _sync
                    .ReportCommandResultAsync(baseUrl, desktopToken, commandId, result, cancellationToken)
                    .ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (CloudSyncException ex) when (ex.StatusCode is 400 or 401 or 403 or 404)
            {
                _logger.Warning(
                    LogCategories.Cloud,
                    $"Could not acknowledge remote command '{commandId:D}' (HTTP {ex.StatusCode}).");
                return;
            }
            catch (Exception ex)
            {
                if (attempt == ResultRetryDelays.Length)
                {
                    _logger.Warning(
                        LogCategories.Cloud,
                        $"Giving up acknowledging remote command '{commandId:D}' after retries ({ex.GetType().Name}).");
                    return;
                }

                var retryDelay = ex is CloudSyncException { RetryAfter: { } ra } && ra > TimeSpan.Zero && ra <= TimeSpan.FromSeconds(10)
                    ? ra
                    : ResultRetryDelays[attempt];
                await _delay(retryDelay, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private void NotifyUiBestEffort(Guid commandId, ProtectionOperationResult result, bool enabled)
    {
        if (_onRemoteCommandExecuted is not null)
        {
            try
            {
                _onRemoteCommandExecuted(commandId, result, enabled);
            }
            catch (Exception ex)
            {
                _logger.Warning(
                    LogCategories.Cloud,
                    $"Could not record executed remote protection change ({ex.GetType().Name}).");
            }
        }

        if (_onRemoteCommandApplied is null)
            return;

        try
        {
            _onRemoteCommandApplied(result, enabled);
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.UI,
                $"Could not notify UI about remote protection change ({ex.GetType().Name}).");
        }
    }

    private bool IsExpired(CloudRemoteCommand command)
    {
        if (command.ServerTimeUtc is { } serverTime && serverTime >= command.ExpiresAtUtc)
            return true;

        var wallNow = _timeProvider.GetUtcNow();
        var elapsedMonotonic = _monotonic.GetTickCount() - _baselineTick;
        var monotonicFloor = elapsedMonotonic > TimeSpan.Zero
            ? _baselineUtc + elapsedMonotonic
            : _baselineUtc;

        var effectiveNow = wallNow >= monotonicFloor ? wallNow : monotonicFloor;
        return effectiveNow >= command.ExpiresAtUtc;
    }

    private void UpdateClockBaseline(DateTimeOffset serverUtc)
    {
        _baselineUtc = serverUtc;
        _baselineTick = _monotonic.GetTickCount();
    }

    private async Task TrimExecutedCommandsIfDueAsync(CancellationToken cancellationToken)
    {
        var now = UtcNow();
        if (_lastTrimAtUtc is { } lastTrim && now - lastTrim < TimeSpan.FromHours(1))
            return;

        _lastTrimAtUtc = now;
        try
        {
            await _executedCommands
                .DeleteOlderThanAsync(now - ExecutedCommandRetention, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Could not trim executed remote command history ({ex.GetType().Name}).");
        }
    }

    private async Task AuditAuthFailureOnceAsync(
        string code,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (_lastAuditFailureAtUtc is { } last && nowUtc - last < TimeSpan.FromHours(1))
            return;

        _lastAuditFailureAtUtc = nowUtc;
        try
        {
            var audit = AuditLog.Record(
                AuditActor.System,
                AuditEventType.CloudSyncFailed,
                $"Cloud command channel rejected token ('{code}').",
                nowUtc,
                metadataJson: null,
                _correlation.Current);
            await _auditLogs.AddAsync(audit, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
        }
    }

    private static string ClassifyExecutionError(Exception ex) => ex switch
    {
        ProtectionEngineException => "protection_engine_error",
        OnboardingIncompleteException => "settings_missing",
        ParentAuthorizationException => "unauthorized",
        ServiceControlException { Code: ServiceControlErrorCode.EngineError } => "protection_engine_error",
        ServiceControlException { Code: ServiceControlErrorCode.SettingsMissing } => "settings_missing",
        ServiceControlException { Code: ServiceControlErrorCode.Unauthorized } => "unauthorized",
        ServiceControlException { Code: ServiceControlErrorCode.Unavailable or ServiceControlErrorCode.Timeout } => "service_unavailable",
        _ => "internal_error",
    };

    private static CloudRemoteCommandResult MapStoredResult(CloudExecutedCommand record)
    {
        var status = record.ResultStatus switch
        {
            "succeeded" => CloudRemoteCommandOutcome.Succeeded,
            "expired" => CloudRemoteCommandOutcome.Expired,
            _ => CloudRemoteCommandOutcome.Failed,
        };
        return new CloudRemoteCommandResult(status, record.ResultCode);
    }

    private static string WireKind(CloudRemoteCommandKind kind) => kind switch
    {
        CloudRemoteCommandKind.EnableProtection => "enable_protection",
        CloudRemoteCommandKind.CaptureSnapshot => "capture_snapshot",
        _ => "disable_protection",
    };

    private static string WireOutcome(CloudRemoteCommandOutcome outcome) => outcome switch
    {
        CloudRemoteCommandOutcome.Succeeded => "succeeded",
        CloudRemoteCommandOutcome.Expired => "expired",
        _ => "failed",
    };

    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;

    private DateTime UtcNow(CloudLink link)
    {
        var now = UtcNow();
        return now < link.UpdatedAtUtc ? link.UpdatedAtUtc : now;
    }
}
