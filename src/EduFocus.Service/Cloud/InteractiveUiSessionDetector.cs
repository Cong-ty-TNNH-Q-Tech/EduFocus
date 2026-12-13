using System.ComponentModel;
using System.Diagnostics;
using EduFocus.Infrastructure.ServiceControl;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.ServiceControl;

namespace EduFocus.Service.Cloud;

/// <summary>
/// Resolves whether the interactive student UI (<c>EduFocus.exe</c>) is running in
/// the active console session so <c>EduFocus.Service</c> polls
/// <see cref="CloudCommandPollFilter.ProtectionOnly"/> while the interactive UI
/// handles <c>capture_snapshot</c>, and automatically falls back to
/// <see cref="CloudCommandPollFilter.All"/> when no verified interactive UI is
/// open so parents receive an immediate <c>snapshot_unsupported</c> response
/// instead of waiting 60 seconds for TTL expiry (#208, #228).
/// </summary>
public static class InteractiveUiSessionDetector
{
    private static readonly string UiProcessName =
        Path.GetFileNameWithoutExtension(ServiceIdentity.UiExecutableName);

    public static CloudCommandPollFilter ResolveServicePollFilter() =>
        IsInteractiveUiRunning()
            ? CloudCommandPollFilter.ProtectionOnly
            : CloudCommandPollFilter.All;

    public static bool IsInteractiveUiRunning() =>
        IsAppInstanceMutexHeld()
        || (IsInteractiveUiBeaconSignaled() && IsInteractiveUiProcessRunning());

    public static bool IsInteractiveUiBeaconSignaled(string eventName = WatchdogNames.GlobalUiSessionEvent)
    {
        if (string.IsNullOrWhiteSpace(eventName))
            return false;

        try
        {
            if (!EventWaitHandle.TryOpenExisting(eventName, out var handle))
                return false;

            using (handle)
            {
                return handle.WaitOne(0);
            }
        }
        catch (UnauthorizedAccessException)
        {
            // An openable Global event with restricted access indicates a live owner,
            // which is still gated by IsInteractiveUiProcessRunning() image-path checks.
            return true;
        }
        catch (Exception ex) when (ex is IOException or WaitHandleCannotBeOpenedException)
        {
            return false;
        }
    }

    public static bool IsAppInstanceMutexHeld(string mutexName = WatchdogNames.AppInstanceMutex)
    {
        if (string.IsNullOrWhiteSpace(mutexName))
            return false;

        try
        {
            if (Mutex.TryOpenExisting(mutexName, out var mutex))
            {
                mutex.Dispose();
                return true;
            }

            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
        catch (Exception ex) when (ex is IOException or WaitHandleCannotBeOpenedException)
        {
            return false;
        }
    }

    public static bool IsVerifiedActiveConsoleUiProcess(
        int candidateProcessId,
        int currentProcessId,
        int candidateSessionId,
        int? activeConsoleSessionId,
        string? candidateImagePath,
        string expectedUiImagePath)
    {
        if (candidateProcessId <= 4 || candidateProcessId == currentProcessId)
            return false;

        if (candidateSessionId <= 0)
            return false;

        if (activeConsoleSessionId is > 0 && candidateSessionId != activeConsoleSessionId.Value)
            return false;

        if (string.IsNullOrWhiteSpace(candidateImagePath) || string.IsNullOrWhiteSpace(expectedUiImagePath))
            return false;

        return WindowsProcessIdentity.PathsEqual(candidateImagePath, expectedUiImagePath);
    }

    private static bool IsInteractiveUiProcessRunning()
    {
        var expectedUiPath = Path.Combine(AppContext.BaseDirectory, ServiceIdentity.UiExecutableName);
        var activeConsoleSessionId = WindowsProcessIdentity.GetActiveConsoleSessionId();
        var currentProcessId = Environment.ProcessId;

        Process[] processes;
        try
        {
            processes = Process.GetProcessesByName(UiProcessName);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or PlatformNotSupportedException)
        {
            return false;
        }

        var found = false;
        foreach (var process in processes)
        {
            using (process)
            {
                if (found)
                    continue;

                try
                {
                    if (process.HasExited)
                        continue;

                    var imagePath = WindowsProcessIdentity.TryGetImagePath(process.Id);
                    if (IsVerifiedActiveConsoleUiProcess(
                            process.Id,
                            currentProcessId,
                            process.SessionId,
                            activeConsoleSessionId,
                            imagePath,
                            expectedUiPath))
                    {
                        found = true;
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                }
            }
        }

        return found;
    }
}
