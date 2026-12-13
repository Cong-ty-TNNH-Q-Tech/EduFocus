using System.IO;
using EduFocus.Infrastructure.Watchdog;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Services;
using EduFocus.UseCases.Watchdog;

namespace EduFocus.WPF.Services;

/// <summary>
/// Resident watchdog loop. One instance per machine (named mutex); it ticks the
/// policy, reacts to stop requests and exits on shutdown. Repeated policy
/// failures exit the loop instead of spinning so the health scheduled task can
/// start a fresh supervisor.
/// </summary>
public sealed class WatchdogHost
{
    private static readonly TimeSpan FailureDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan DelaySlice = TimeSpan.FromMilliseconds(250);
    private const int MaxConsecutiveFailures = 5;

    private readonly IWatchdogUseCase _watchdog;
    private readonly WatchdogOptions _options;
    private readonly WatchdogRuntimeFiles _files;
    private readonly IAppLogger _logger;
    private readonly string _installerShutdownEventName;
    private int _installerShutdownSignaled;

    public WatchdogHost(
        IWatchdogUseCase watchdog,
        WatchdogOptions options,
        WatchdogRuntimeFiles files,
        IAppLogger logger,
        string installerShutdownEventName = WatchdogNames.InstallerShutdownEvent)
    {
        _watchdog = watchdog ?? throw new ArgumentNullException(nameof(watchdog));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _installerShutdownEventName = string.IsNullOrWhiteSpace(installerShutdownEventName)
            ? WatchdogNames.InstallerShutdownEvent
            : installerShutdownEventName;
    }

    /// <summary>Runs until the watchdog should stop; returns when this instance is done.</summary>
    public async Task RunAsync(bool loginStart)
    {
        _files.EnsureDirectory();

        if (_files.IsShutdownInProgressForCurrentBoot())
        {
            _logger.Info(
                LogCategories.Watchdog,
                "Watchdog did not start because Windows shutdown for this boot is in progress.");
            return;
        }

        Mutex? mutex = null;
        var ownsMutex = false;

        try
        {
            ownsMutex = TryAcquireWatchdogMutex(
                WatchdogNames.WatchdogMutexForCurrentProcess,
                _logger,
                out mutex);

            if (!ownsMutex)
            {
                return;
            }

            _files.TryDelete(_files.StopRequestPath);
            Volatile.Write(ref _installerShutdownSignaled, 0);
            using var stopEvent = TryCreateStopEvent();
            using var installerShutdownListener = InstallerShutdownSignal.TryCreateListener(
                () =>
                {
                    Volatile.Write(ref _installerShutdownSignaled, 1);
                    try
                    {
                        stopEvent?.Set();
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                },
                _installerShutdownEventName);
            _files.WriteWatchdogPid(Environment.ProcessId);

            await RunLoopAsync(loginStart, stopEvent);
        }
        finally
        {
            if (ownsMutex)
            {
                _files.DeleteWatchdogPid();

                try
                {
                    mutex?.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                    // The mutex was already abandoned or released.
                }
            }

            mutex?.Dispose();
        }
    }

    public static bool TryAcquireWatchdogMutex(
        string mutexName,
        IAppLogger logger,
        out Mutex? mutex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mutexName);
        ArgumentNullException.ThrowIfNull(logger);

        mutex = null;
        try
        {
            var candidate = new Mutex(initiallyOwned: false, mutexName);
            bool acquired;
            try
            {
                acquired = candidate.WaitOne(0, exitContext: false);
            }
            catch (AbandonedMutexException)
            {
                // A previous supervisor crashed while holding the mutex; WaitOne transferred ownership to us.
                acquired = true;
                logger.Warning(
                    LogCategories.Watchdog,
                    "Recovered an abandoned watchdog mutex from a terminated supervisor process.");
            }

            if (!acquired)
            {
                candidate.Dispose();
                logger.Info(LogCategories.Watchdog, "Another watchdog instance is already running.");
                return false;
            }

            mutex = candidate;
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            logger.Error(LogCategories.Watchdog, "The watchdog mutex could not be acquired.", ex);
            mutex?.Dispose();
            mutex = null;
            return false;
        }
    }

    private async Task RunLoopAsync(bool loginStart, EventWaitHandle? stopEvent)
    {
        var failures = 0;
        var firstTick = true;

        _logger.Info(
            LogCategories.Watchdog,
            $"Watchdog loop started (pid={Environment.ProcessId}, login={loginStart}).");

        while (true)
        {
            if (Environment.HasShutdownStarted || IsStopRequested(stopEvent))
            {
                _logger.Info(LogCategories.Watchdog, "Watchdog loop stopped by a stop/shutdown signal.");
                return;
            }

            WatchdogTickResult result;

            try
            {
                result = await _watchdog.TickAsync(firstTick && loginStart);
                failures = 0;
            }
            catch (Exception ex)
            {
                failures++;
                _logger.Error(LogCategories.Watchdog, "A watchdog tick failed.", ex);

                if (failures >= MaxConsecutiveFailures)
                {
                    _logger.Error(
                        LogCategories.Watchdog,
                        "Watchdog is exiting after repeated tick failures; the health task will retry.");
                    return;
                }

                result = WatchdogTickResult.Wait(FailureDelay);
            }

            firstTick = false;

            if (result.Action is WatchdogTickAction.Stop
                or WatchdogTickAction.StartedAppAtLogin
                or WatchdogTickAction.GaveUp)
            {
                _logger.Info(
                    LogCategories.Watchdog,
                    $"Watchdog action '{result.Action}' ends this watchdog run.");
                return;
            }

            if (!await DelayAsync(result.Delay, stopEvent))
            {
                _logger.Info(LogCategories.Watchdog, "Watchdog loop stopped during its delay window.");
                return;
            }
        }
    }

    private async Task<bool> DelayAsync(TimeSpan delay, EventWaitHandle? stopEvent)
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();

        while (true)
        {
            if (Environment.HasShutdownStarted || IsStopRequested(stopEvent))
                return false;

            var remaining = delay - System.Diagnostics.Stopwatch.GetElapsedTime(start);
            if (remaining <= TimeSpan.Zero)
                return true;

            await Task.Delay(remaining < DelaySlice ? remaining : DelaySlice);
        }
    }

    private bool IsStopRequested(EventWaitHandle? stopEvent)
    {
        if (Volatile.Read(ref _installerShutdownSignaled) != 0)
            return true;

        if (stopEvent?.WaitOne(0) == true)
            return true;

        if (!_files.HasStopRequest())
            return false;

        _files.TryDelete(_files.StopRequestPath);
        return true;
    }

    private EventWaitHandle? TryCreateStopEvent()
    {
        try
        {
            return new EventWaitHandle(
                initialState: false,
                EventResetMode.AutoReset,
                WatchdogNames.WatchdogStopEventForCurrentProcess);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            _logger.Warning(
                LogCategories.Watchdog,
                "The watchdog stop event is unavailable; stop requests still work through the stop file.");
            return null;
        }
    }
}
