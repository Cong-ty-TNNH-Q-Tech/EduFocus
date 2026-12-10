using System.Collections.Concurrent;

namespace EduFocus.Cloud.Api.Commands;

public sealed class CommandWaitRegistry
{
    private readonly ConcurrentDictionary<Guid, WaitBucket> _buckets = new();

    public async Task<bool> WaitAsync(
        Guid desktopDeviceId,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        if (timeout <= TimeSpan.Zero)
        {
            return false;
        }

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var bucket = _buckets.GetOrAdd(desktopDeviceId, static _ => new WaitBucket());
        bucket.Add(tcs);

        try
        {
            return await tcs.Task.WaitAsync(timeout, cancellationToken);
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            bucket.Remove(tcs);
        }
    }

    public void Notify(Guid desktopDeviceId)
    {
        if (_buckets.TryGetValue(desktopDeviceId, out var bucket))
        {
            bucket.SignalAll();
        }
    }

    private sealed class WaitBucket
    {
        private readonly object _gate = new();
        private readonly List<TaskCompletionSource<bool>> _waiters = [];

        public void Add(TaskCompletionSource<bool> waiter)
        {
            lock (_gate)
            {
                _waiters.Add(waiter);
            }
        }

        public void Remove(TaskCompletionSource<bool> waiter)
        {
            lock (_gate)
            {
                _waiters.Remove(waiter);
            }
        }

        public void SignalAll()
        {
            TaskCompletionSource<bool>[] snapshot;
            lock (_gate)
            {
                if (_waiters.Count == 0)
                {
                    return;
                }

                snapshot = [.. _waiters];
                _waiters.Clear();
            }

            foreach (var waiter in snapshot)
            {
                waiter.TrySetResult(true);
            }
        }
    }
}
