using System.Collections.Concurrent;

namespace EduFocus.Cloud.Api.Commands;

public sealed class CommandWaitRegistry
{
    private readonly ConcurrentDictionary<Guid, WaitBucket> _buckets = new();

    public int ActiveBucketCount => _buckets.Count;

    public WaitSubscription Subscribe(Guid desktopDeviceId)
    {
        var waiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        while (true)
        {
            var bucket = _buckets.GetOrAdd(desktopDeviceId, static _ => new WaitBucket());
            if (bucket.TryAdd(waiter))
            {
                return new WaitSubscription(this, desktopDeviceId, bucket, waiter);
            }
        }
    }

    public async Task<bool> WaitAsync(
        Guid desktopDeviceId,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        if (timeout <= TimeSpan.Zero)
        {
            return false;
        }

        using var subscription = Subscribe(desktopDeviceId);
        return await subscription.WaitAsync(timeout, cancellationToken);
    }

    public void Notify(Guid desktopDeviceId)
    {
        if (_buckets.TryGetValue(desktopDeviceId, out var bucket))
        {
            bucket.SignalAll(result: true);
        }
    }

    public void RemoveDevice(Guid desktopDeviceId)
    {
        if (_buckets.TryRemove(desktopDeviceId, out var bucket))
        {
            bucket.CloseAndSignalAll(result: false);
        }
    }

    private void Unsubscribe(Guid desktopDeviceId, WaitBucket bucket, TaskCompletionSource<bool> waiter)
    {
        if (bucket.RemoveAndTryCloseIfEmpty(waiter))
        {
            ((ICollection<KeyValuePair<Guid, WaitBucket>>)_buckets)
                .Remove(KeyValuePair.Create(desktopDeviceId, bucket));
        }
    }

    public sealed class WaitSubscription : IDisposable
    {
        private readonly CommandWaitRegistry _owner;
        private readonly Guid _desktopDeviceId;
        private readonly WaitBucket _bucket;
        private readonly TaskCompletionSource<bool> _waiter;
        private int _disposed;

        internal WaitSubscription(
            CommandWaitRegistry owner,
            Guid desktopDeviceId,
            WaitBucket bucket,
            TaskCompletionSource<bool> waiter)
        {
            _owner = owner;
            _desktopDeviceId = desktopDeviceId;
            _bucket = bucket;
            _waiter = waiter;
        }

        public async Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            if (timeout <= TimeSpan.Zero)
            {
                return _waiter.Task.IsCompletedSuccessfully && _waiter.Task.Result;
            }

            try
            {
                return await _waiter.Task.WaitAsync(timeout, cancellationToken);
            }
            catch (TimeoutException)
            {
                return false;
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                _owner.Unsubscribe(_desktopDeviceId, _bucket, _waiter);
            }
        }
    }

    internal sealed class WaitBucket
    {
        private readonly object _gate = new();
        private readonly List<TaskCompletionSource<bool>> _waiters = [];
        private bool _closed;

        public bool TryAdd(TaskCompletionSource<bool> waiter)
        {
            lock (_gate)
            {
                if (_closed)
                {
                    return false;
                }

                _waiters.Add(waiter);
                return true;
            }
        }

        public bool RemoveAndTryCloseIfEmpty(TaskCompletionSource<bool> waiter)
        {
            lock (_gate)
            {
                _waiters.Remove(waiter);
                if (_waiters.Count == 0 && !_closed)
                {
                    _closed = true;
                    return true;
                }

                return false;
            }
        }

        public void SignalAll(bool result)
        {
            TaskCompletionSource<bool>[] snapshot;
            lock (_gate)
            {
                if (_waiters.Count == 0)
                {
                    return;
                }

                snapshot = [.. _waiters];
            }

            foreach (var waiter in snapshot)
            {
                waiter.TrySetResult(result);
            }
        }

        public void CloseAndSignalAll(bool result)
        {
            TaskCompletionSource<bool>[] snapshot;
            lock (_gate)
            {
                _closed = true;
                if (_waiters.Count == 0)
                {
                    return;
                }

                snapshot = [.. _waiters];
                _waiters.Clear();
            }

            foreach (var waiter in snapshot)
            {
                waiter.TrySetResult(result);
            }
        }
    }
}
