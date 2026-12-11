using System.Diagnostics;

namespace EduFocus.Parent.Core.Push;

/// <summary>
/// Serializes foreground WebSocket push stream start, restart, and stop transitions
/// so two stream loops can never run concurrently, stale <c>OnDestroy</c> callbacks
/// from a replaced Android Service instance cannot kill a sticky-restarted stream (#178),
/// and no <see cref="CancellationTokenSource"/> is ever disposed while an active loop
/// may still observe its token (#159).
/// </summary>
public sealed class PushStreamLifecycleCoordinator : IDisposable
{
    private readonly Func<CancellationToken, Task> _loopRunner;
    private readonly Action<int, object?>? _onUnexpectedStop;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly object _stateLock = new();

    private CancellationTokenSource? _activeCts;
    private Task? _activeLoopTask;
    private long _activeGeneration;
    private long _commandSequence;
    private long _activeStartTicket;
    private object? _activeOwner;
    private object? _latestStartOwner;
    private int _latestStartId;
    private int _isRunning;
    private bool _disposed;

    public PushStreamLifecycleCoordinator(
        Func<CancellationToken, Task> loopRunner,
        Action<int>? onUnexpectedStop = null)
        : this(
            loopRunner,
            onUnexpectedStop is null
                ? null
                : (startId, _) => onUnexpectedStop(startId))
    {
    }

    public PushStreamLifecycleCoordinator(
        Func<CancellationToken, Task> loopRunner,
        Action<int, object?>? onUnexpectedStop)
    {
        _loopRunner = loopRunner ?? throw new ArgumentNullException(nameof(loopRunner));
        _onUnexpectedStop = onUnexpectedStop;
    }

    public event Action? StateChanged;

    public bool IsRunning => Volatile.Read(ref _isRunning) == 1;

    public Task StartAsync(
        bool restart = false,
        int startId = 0,
        CancellationToken cancellationToken = default) =>
        StartAsync(restart, startId, owner: null, cancellationToken);

    public async Task StartAsync(
        bool restart,
        int startId,
        object? owner,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        long ticket;
        lock (_stateLock)
        {
            ticket = ++_commandSequence;
            _latestStartOwner = owner;
        }

        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            Task? taskToAwait = null;
            CancellationTokenSource? ctsToCancel = null;

            lock (_stateLock)
            {
                if (ticket < _commandSequence)
                {
                    return;
                }

                var ownerChanged = owner is not null
                    && _activeOwner is not null
                    && !ReferenceEquals(owner, _activeOwner);

                if (startId != 0 || _latestStartId == 0 || ownerChanged)
                {
                    _latestStartId = startId;
                }

                if (_activeLoopTask is { IsCompleted: false } runningTask)
                {
                    if (!restart && !ownerChanged)
                    {
                        _activeStartTicket = ticket;
                        if (owner is not null)
                            _activeOwner = owner;
                        return;
                    }

                    taskToAwait = runningTask;
                    ctsToCancel = _activeCts;
                }
            }

            if (taskToAwait is not null)
            {
                CancelSafely(ctsToCancel);
                await AwaitLoopQuietlyAsync(taskToAwait).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();

            CancellationTokenSource? nextCts = null;
            lock (_stateLock)
            {
                if (ticket < _commandSequence || _disposed)
                {
                    return;
                }

                nextCts = new CancellationTokenSource();
                var generation = ++_activeGeneration;
                _activeStartTicket = ticket;
                _activeOwner = owner;
                if (startId != 0 || _latestStartId == 0)
                {
                    _latestStartId = startId;
                }

                _activeCts = nextCts;
                Interlocked.Exchange(ref _isRunning, 1);
                _activeLoopTask = RunLoopCoreAsync(nextCts, generation, owner);
            }

            NotifyStateChanged();
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public Task StopAsync(CancellationToken cancellationToken = default) =>
        StopAsync(owner: null, cancellationToken);

    public async Task StopAsync(
        object? owner,
        CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        long ticket;
        lock (_stateLock)
        {
            if (owner is not null)
            {
                // Ignore stale OnDestroy from a replaced Service instance when a newer
                // Service instance already owns (or has queued) the stream (#178).
                if (!ReferenceEquals(_activeOwner, owner)
                    || (_latestStartOwner is not null && !ReferenceEquals(_latestStartOwner, owner)))
                {
                    return;
                }
            }

            ticket = ++_commandSequence;
            _latestStartOwner = null;
        }

        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Task? taskToAwait;
            CancellationTokenSource? ctsToCancel;
            var wasRunning = false;

            lock (_stateLock)
            {
                // A newer StartAsync already entered _lifecycleGate before this StopAsync.
                if (ticket < _activeStartTicket)
                {
                    return;
                }

                if (owner is not null && !ReferenceEquals(_activeOwner, owner))
                {
                    return;
                }

                taskToAwait = _activeLoopTask;
                ctsToCancel = _activeCts;
                _activeCts = null;
                _activeLoopTask = null;
                _activeOwner = null;
                _activeGeneration++;
                wasRunning = Interlocked.Exchange(ref _isRunning, 0) == 1;
            }

            if (wasRunning)
            {
                NotifyStateChanged();
            }

            if (taskToAwait is not null)
            {
                CancelSafely(ctsToCancel);
                await AwaitLoopQuietlyAsync(taskToAwait).ConfigureAwait(false);
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CancellationTokenSource? ctsToCancel;
        lock (_stateLock)
        {
            _commandSequence++;
            ctsToCancel = _activeCts;
            _activeCts = null;
            _activeLoopTask = null;
            _activeOwner = null;
            _latestStartOwner = null;
            _activeGeneration++;
            Interlocked.Exchange(ref _isRunning, 0);
        }

        CancelSafely(ctsToCancel);
    }

    private async Task RunLoopCoreAsync(
        CancellationTokenSource cts,
        long generation,
        object? loopOwner)
    {
        var token = cts.Token;
        try
        {
            await _loopRunner(token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"Push stream loop stopped: {exception.GetType().Name}");
        }
        finally
        {
            var wasCancelled = cts.IsCancellationRequested;
            var isCurrentGeneration = false;
            var stopStartId = 0;

            lock (_stateLock)
            {
                if (_activeGeneration == generation && ReferenceEquals(_activeCts, cts))
                {
                    _activeCts = null;
                    _activeLoopTask = null;
                    _activeOwner = null;
                    stopStartId = _latestStartId;
                    Interlocked.Exchange(ref _isRunning, 0);
                    isCurrentGeneration = true;
                }
            }

            try
            {
                cts.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }

            if (isCurrentGeneration)
            {
                NotifyStateChanged();
                if (!wasCancelled)
                {
                    try
                    {
                        _onUnexpectedStop?.Invoke(stopStartId, loopOwner);
                    }
                    catch (Exception exception)
                    {
                        Debug.WriteLine($"Push stream stop callback failed: {exception.GetType().Name}");
                    }
                }
            }
        }
    }

    private void NotifyStateChanged()
    {
        var handlers = StateChanged;
        if (handlers is null)
        {
            return;
        }

        foreach (var subscriber in handlers.GetInvocationList())
        {
            try
            {
                ((Action)subscriber)();
            }
            catch (Exception exception)
            {
                Debug.WriteLine($"Push stream state listener failed: {exception.GetType().Name}");
            }
        }
    }

    private static void CancelSafely(CancellationTokenSource? cts)
    {
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private static async Task AwaitLoopQuietlyAsync(Task loopTask)
    {
        try
        {
            await loopTask.ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }
}
