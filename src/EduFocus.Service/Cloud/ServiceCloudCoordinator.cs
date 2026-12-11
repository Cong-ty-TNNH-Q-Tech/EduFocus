using EduFocus.Infrastructure.Cloud;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Services;
using EduFocus.UseCases.Cloud;

namespace EduFocus.Service.Cloud;

public interface IServiceCloudCoordinator : IDisposable
{
    void Start();

    void Wake();

    Task StopAsync(TimeSpan timeout, CancellationToken cancellationToken = default);
}

public sealed record ServiceCloudOptions
{
    public TimeSpan SummaryInterval { get; init; } = TimeSpan.FromMinutes(30);

    public TimeSpan BlockedAttemptInterval { get; init; } = TimeSpan.FromSeconds(5);
}

/// <summary>
/// Owns background Cloud Relay polling and outbox draining inside the Windows
/// Service (#172) so remote protection commands, protection_state updates,
/// blocked-attempt alerts, tamper scans, daily summaries and ended-session
/// reports continue working while the WPF window is closed or the user is
/// signed out.
/// </summary>
public sealed class ServiceCloudCoordinator : IServiceCloudCoordinator
{
    private readonly CloudSyncWorker _syncWorker;
    private readonly CloudCommandWorker _commandWorker;
    private readonly CloudDailySummaryProducer _summaries;
    private readonly CloudSecurityAlertProducer _security;
    private readonly CloudBlockedAttemptProducer _blockedAttempts;
    private readonly CloudSessionActivityReportProducer _sessionReports;
    private readonly CloudProtectionStateProducer _protectionStates;
    private readonly IProtectionUseCase _protection;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly ServiceCloudOptions _options;

    private readonly object _lifecycleLock = new();
    private CancellationTokenSource? _cts;
    private Task? _summaryLoop;
    private Task? _blockedAttemptLoop;
    private int _publishingSummary;
    private int _publishingBlockedAttempts;
    private bool _started;
    private bool _stopped;
    private bool _disposed;

    public ServiceCloudCoordinator(
        CloudSyncWorker syncWorker,
        CloudCommandWorker commandWorker,
        CloudDailySummaryProducer summaries,
        CloudSecurityAlertProducer security,
        CloudBlockedAttemptProducer blockedAttempts,
        CloudSessionActivityReportProducer sessionReports,
        CloudProtectionStateProducer protectionStates,
        IProtectionUseCase protection,
        IAppLogger logger,
        TimeProvider timeProvider,
        ServiceCloudOptions? options = null)
    {
        _syncWorker = syncWorker ?? throw new ArgumentNullException(nameof(syncWorker));
        _commandWorker = commandWorker ?? throw new ArgumentNullException(nameof(commandWorker));
        _summaries = summaries ?? throw new ArgumentNullException(nameof(summaries));
        _security = security ?? throw new ArgumentNullException(nameof(security));
        _blockedAttempts = blockedAttempts ?? throw new ArgumentNullException(nameof(blockedAttempts));
        _sessionReports = sessionReports ?? throw new ArgumentNullException(nameof(sessionReports));
        _protectionStates = protectionStates ?? throw new ArgumentNullException(nameof(protectionStates));
        _protection = protection ?? throw new ArgumentNullException(nameof(protection));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _options = options ?? new ServiceCloudOptions();
    }

    public void Start()
    {
        CancellationToken token;
        lock (_lifecycleLock)
        {
            if (_disposed || _stopped || _started)
                return;

            _started = true;
            _cts = new CancellationTokenSource();
            token = _cts.Token;
        }

        _syncWorker.Start();
        _commandWorker.Start();

        _ = Task.Run(() => PublishStartupAndLoopsAsync(token), CancellationToken.None);
    }

    public void Wake()
    {
        CancellationToken token;
        lock (_lifecycleLock)
        {
            if (_disposed || _stopped || !_started || _cts is null)
                return;

            token = _cts.Token;
        }

        _commandWorker.NotifyLinkChanged();
        _syncWorker.NotifyNewEvent();

        // When pairing completes from the UI, immediately publish current
        // protection_state, daily summary and any catch-up session reports.
        _ = Task.Run(async () =>
        {
            await PublishSummaryAndStateAsync(requireProtectionOn: false, token).ConfigureAwait(false);
            await _sessionReports.TryPublishRecentAsync(token).ConfigureAwait(false);
            _syncWorker.NotifyNewEvent();
        }, CancellationToken.None);
    }

    public async Task StopAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        CancellationTokenSource? cts;
        Task? summaryLoop;
        Task? blockedLoop;

        lock (_lifecycleLock)
        {
            if (!_started || _stopped)
                return;

            _stopped = true;
            cts = _cts;
            summaryLoop = _summaryLoop;
            blockedLoop = _blockedAttemptLoop;
            _cts = null;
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

        var totalMs = Math.Max(500, timeout.TotalMilliseconds);
        var commandBudget = TimeSpan.FromMilliseconds(totalMs * 0.5);
        var syncBudget = TimeSpan.FromMilliseconds(totalMs * 0.5);

        await _commandWorker.StopAsync(commandBudget, cancellationToken).ConfigureAwait(false);
        await _syncWorker.FlushAndStopAsync(syncBudget, cancellationToken).ConfigureAwait(false);

        var loopTasks = new List<Task>(2);
        if (summaryLoop is not null)
            loopTasks.Add(summaryLoop);
        if (blockedLoop is not null)
            loopTasks.Add(blockedLoop);

        if (loopTasks.Count > 0)
        {
            try
            {
                await Task.WhenAll(loopTasks)
                    .WaitAsync(TimeSpan.FromSeconds(1), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch
            {
            }
        }

        cts?.Dispose();
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        try
        {
            _cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        _commandWorker.Dispose();
        _syncWorker.Dispose();
        _cts?.Dispose();
    }

    private async Task PublishStartupAndLoopsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await PublishSummaryAndStateAsync(requireProtectionOn: false, cancellationToken).ConfigureAwait(false);
            await PublishBlockedAttemptsAsync(cancellationToken).ConfigureAwait(false);
            await _sessionReports.TryPublishRecentAsync(cancellationToken).ConfigureAwait(false);
            _syncWorker.NotifyNewEvent();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Initial service cloud publish encountered an error ({ex.GetType().Name}).");
        }

        lock (_lifecycleLock)
        {
            if (_stopped || _disposed || cancellationToken.IsCancellationRequested)
                return;

            _summaryLoop = Task.Run(() => RunSummaryLoopAsync(cancellationToken), CancellationToken.None);
            _blockedAttemptLoop = Task.Run(() => RunBlockedAttemptLoopAsync(cancellationToken), CancellationToken.None);
        }
    }

    private async Task RunSummaryLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(_options.SummaryInterval, _timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                await PublishSummaryAndStateAsync(requireProtectionOn: true, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task RunBlockedAttemptLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(_options.BlockedAttemptInterval, _timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                await PublishBlockedAttemptsAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task PublishSummaryAndStateAsync(bool requireProtectionOn, CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _publishingSummary, 1) != 0)
            return;

        try
        {
            var isEnabled = !requireProtectionOn || await IsProtectionOnAsync(cancellationToken).ConfigureAwait(false);
            if (isEnabled)
                await _summaries.TryPublishAsync(cancellationToken).ConfigureAwait(false);

            await _protectionStates.TryPublishAsync(overrideSource: null, cancellationToken).ConfigureAwait(false);
            await _security.TryScanAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Service cloud summary/state tick failed ({ex.GetType().Name}).");
        }
        finally
        {
            Interlocked.Exchange(ref _publishingSummary, 0);
        }
    }

    private async Task PublishBlockedAttemptsAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _publishingBlockedAttempts, 1) != 0)
            return;

        try
        {
            await _blockedAttempts.TryPublishAsync(cancellationToken).ConfigureAwait(false);
            await _security.TryScanAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Service blocked-attempt cloud tick failed ({ex.GetType().Name}).");
        }
        finally
        {
            Interlocked.Exchange(ref _publishingBlockedAttempts, 0);
        }
    }

    private async Task<bool> IsProtectionOnAsync(CancellationToken cancellationToken)
    {
        try
        {
            return (await _protection.GetStatusAsync(cancellationToken).ConfigureAwait(false)).IsEnabled;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Could not read protection state for service cloud summary ({ex.GetType().Name}).");
            return false;
        }
    }
}
