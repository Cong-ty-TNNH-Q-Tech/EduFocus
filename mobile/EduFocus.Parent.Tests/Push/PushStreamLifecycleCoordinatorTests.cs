using EduFocus.Parent.Core.Push;

namespace EduFocus.Parent.Tests.Push;

public sealed class PushStreamLifecycleCoordinatorTests
{
    [Fact]
    public async Task Start_without_restart_does_not_create_duplicate_loop()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var activeCount = 0;
        var maxConcurrent = 0;
        var launchCount = 0;

        using var coordinator = new PushStreamLifecycleCoordinator(async token =>
        {
            Interlocked.Increment(ref launchCount);
            var current = Interlocked.Increment(ref activeCount);
            UpdateMax(ref maxConcurrent, current);
            started.TrySetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            finally
            {
                Interlocked.Decrement(ref activeCount);
            }
        });

        await coordinator.StartAsync(restart: false, startId: 1);
        await started.Task;
        await coordinator.StartAsync(restart: false, startId: 2);

        Assert.True(coordinator.IsRunning);
        Assert.Equal(1, launchCount);
        Assert.Equal(1, maxConcurrent);

        await coordinator.StopAsync();
        Assert.False(coordinator.IsRunning);
        Assert.Equal(0, Volatile.Read(ref activeCount));
    }

    [Fact]
    public async Task Restart_awaits_previous_loop_shutdown_before_starting_next_or_disposing_cts()
    {
        var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowFirstToExit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var activeCount = 0;
        var maxConcurrent = 0;
        var launchCount = 0;
        Exception? tokenAccessAfterCancelException = null;

        using var coordinator = new PushStreamLifecycleCoordinator(async token =>
        {
            var runIndex = Interlocked.Increment(ref launchCount);
            var current = Interlocked.Increment(ref activeCount);
            UpdateMax(ref maxConcurrent, current);

            try
            {
                if (runIndex == 1)
                {
                    firstEntered.TrySetResult();
                    try
                    {
                        await Task.Delay(Timeout.InfiniteTimeSpan, token);
                    }
                    catch (OperationCanceledException)
                    {
                        await allowFirstToExit.Task;
                        try
                        {
                            // Accessing WaitHandle throws ObjectDisposedException if CTS was disposed early.
                            _ = token.WaitHandle;
                        }
                        catch (Exception ex)
                        {
                            tokenAccessAfterCancelException = ex;
                        }
                    }
                }
                else
                {
                    secondEntered.TrySetResult();
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                }
            }
            finally
            {
                Interlocked.Decrement(ref activeCount);
            }
        });

        await coordinator.StartAsync(restart: false, startId: 1);
        await firstEntered.Task;

        var restartTask = coordinator.StartAsync(restart: true, startId: 2);
        Assert.False(restartTask.IsCompleted);
        Assert.False(secondEntered.Task.IsCompleted);

        allowFirstToExit.SetResult();
        await restartTask;
        await secondEntered.Task;

        Assert.Null(tokenAccessAfterCancelException);
        Assert.Equal(2, launchCount);
        Assert.Equal(1, maxConcurrent);
        Assert.True(coordinator.IsRunning);

        await coordinator.StopAsync();
        Assert.False(coordinator.IsRunning);
    }

    [Fact]
    public async Task Natural_loop_exit_invokes_unexpected_stop_callback_but_explicit_stop_does_not()
    {
        var unexpectedStopIds = new List<int>();
        var exitFirstLoop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stoppedTcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        var runCount = 0;
        using var coordinator = new PushStreamLifecycleCoordinator(
            async token =>
            {
                var index = Interlocked.Increment(ref runCount);
                if (index == 1)
                {
                    await exitFirstLoop.Task;
                    return;
                }

                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            },
            onUnexpectedStop: id =>
            {
                unexpectedStopIds.Add(id);
                stoppedTcs.TrySetResult(id);
            });

        await coordinator.StartAsync(restart: false, startId: 42);
        exitFirstLoop.SetResult();
        var stoppedId = await stoppedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(42, stoppedId);
        Assert.False(coordinator.IsRunning);

        await coordinator.StartAsync(restart: false, startId: 99);
        await coordinator.StopAsync();

        Assert.Single(unexpectedStopIds);
    }

    [Fact]
    public async Task Duplicate_StartAsync_without_restart_updates_latest_startId_passed_to_unexpected_stop()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var exitLoop = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stoppedTcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        using var coordinator = new PushStreamLifecycleCoordinator(
            async _ =>
            {
                entered.TrySetResult();
                await exitLoop.Task;
            },
            onUnexpectedStop: id => stoppedTcs.TrySetResult(id));

        await coordinator.StartAsync(restart: false, startId: 1);
        await entered.Task;

        // Android redelivers OnStartCommand with a new startId while the loop is already running.
        await coordinator.StartAsync(restart: false, startId: 7);

        exitLoop.SetResult();
        var actualStopId = await stoppedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(7, actualStopId);
    }

    [Fact]
    public async Task Stale_OnDestroy_stop_from_previous_owner_cannot_kill_sticky_restarted_owner_stream()
    {
        var firstEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowFirstExit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var owner1 = new object();
        var owner2 = new object();
        var unexpectedOwners = new List<object?>();
        var launchCount = 0;

        using var coordinator = new PushStreamLifecycleCoordinator(
            async token =>
            {
                var run = Interlocked.Increment(ref launchCount);
                if (run == 1)
                {
                    firstEntered.TrySetResult();
                    try
                    {
                        await Task.Delay(Timeout.InfiniteTimeSpan, token);
                    }
                    catch (OperationCanceledException)
                    {
                        await allowFirstExit.Task;
                    }
                }
                else
                {
                    secondEntered.TrySetResult();
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                }
            },
            onUnexpectedStop: (_, owner) => unexpectedOwners.Add(owner));

        await coordinator.StartAsync(restart: false, startId: 1, owner: owner1);
        await firstEntered.Task;

        // Owner 1 begins slow OnDestroy teardown while sticky restart creates Owner 2 (restart: false, startId: 1).
        var stopOwner1Task = coordinator.StopAsync(owner: owner1);
        var startOwner2Task = coordinator.StartAsync(restart: false, startId: 1, owner: owner2);

        allowFirstExit.SetResult();
        await Task.WhenAll(stopOwner1Task, startOwner2Task);
        await secondEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(coordinator.IsRunning);
        Assert.Equal(2, launchCount);

        // Late/duplicate OnDestroy from owner1 must be ignored while owner2 owns the stream.
        await coordinator.StopAsync(owner: owner1);
        Assert.True(coordinator.IsRunning);
        Assert.Empty(unexpectedOwners);

        await coordinator.StopAsync(owner: owner2);
        Assert.False(coordinator.IsRunning);
    }

    private static void UpdateMax(ref int target, int candidate)
    {
        while (true)
        {
            var snapshot = Volatile.Read(ref target);
            if (candidate <= snapshot)
            {
                return;
            }

            if (Interlocked.CompareExchange(ref target, candidate, snapshot) == snapshot)
            {
                return;
            }
        }
    }
}
