using System.Diagnostics;

namespace EduFocus.Parent.Core.Push;

/// <summary>
/// Serializes foreground WebSocket push stream start, restart, and stop transitions
/// so two stream loops can never run concurrently and no <see cref="CancellationTokenSource"/>
/// is ever disposed while an active loop may still observe its token (#159).
/// </summary>
public sealed class PushStreamLifecycleCoordinator : IDisposable
{
    private readonly Func<CancellationToken, Task> _loopRunner;
    private readonly Action<int>? _onUnexpectedStop;
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly object _stateLock = new();

    private CancellationTokenSource? _activeCts;
    private Task? _activeLoopTask;
    private long _activeGeneration;
    private int _latestStartId;
    private int _isRunning;
    private bool _disposed;

    public PushStreamLifecycleCoordinator(
        Func<CancellationToken, Task> loopRunner,
        Action<int>? onUnexpectedStop = null)
    {
        _loopRunner = loopRunner ?? throw new ArgumentNullException(nameof(loopRunner));
        _onUnexpectedStop = onUnexpectedStop;
    }

    public event Action? StateChanged;

    public bool IsRunning => Volatile.Read(ref _isRunning) == 1;

    public async Task StartAsync(
        bool restart = false,
        int startId = 0,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            Task? taskToAwait = null;
            CancellationTokenSource? ctsToCancel = null;

            lock (_stateLock)
            {
                if (startId != 0 || _latestStartId == 0)
                {
                    _latestStartId = startId;
                }

                if (_activeLoopTask is { IsCompleted: false } runningTask)
                {
                    if (!restart)
                    {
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

            var nextCts = new CancellationTokenSource();
            long generation;
            lock (_stateLock)
            {
                generation = ++_activeGeneration;
                if (startId != 0 || _latestStartId == 0)
                {
                    _latestStartId = startId;
                }

                _activeCts = nextCts;
                Interlocked.Exchange(ref _isRunning, 1);
                _activeLoopTask = RunLoopCoreAsync(nextCts, generation);
            }

            NotifyStateChanged();
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return;
        }

        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Task? taskToAwait;
            CancellationTokenSource? ctsToCancel;
            var wasRunning = false;

            lock (_stateLock)
            {
                taskToAwait = _activeLoopTask;
                ctsToCancel = _activeCts;
                _activeCts = null;
                _activeLoopTask = null;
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
            ctsToCancel = _activeCts;
            _activeCts = null;
            _activeLoopTask = null;
            _activeGeneration++;
            Interlocked.Exchange(ref _isRunning, 0);
        }

        CancelSafely(ctsToCancel);
    }

    private async Task RunLoopCoreAsync(
        CancellationTokenSource cts,
        long generation)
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
                        _onUnexpectedStop?.Invoke(stopStartId);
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
