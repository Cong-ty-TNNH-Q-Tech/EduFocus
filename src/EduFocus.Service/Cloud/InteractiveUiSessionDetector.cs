using System.ComponentModel;
using System.Diagnostics;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.ServiceControl;

namespace EduFocus.Service.Cloud;

/// <summary>
/// Resolves whether the interactive student UI (<c>EduFocus.exe</c>) is running so
/// <c>EduFocus.Service</c> polls <see cref="CloudCommandPollFilter.ProtectionOnly"/>
/// while the interactive session handles <c>capture_snapshot</c>, and automatically
/// polls <see cref="CloudCommandPollFilter.All"/> when no interactive UI session is
/// open so parents receive an immediate <c>snapshot_unsupported</c> response instead
/// of waiting 60 seconds for TTL expiry (#208).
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
        IsAppInstanceMutexHeld() || IsInteractiveUiProcessRunning();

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

    private static bool IsInteractiveUiProcessRunning()
    {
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
                    if (process.Id != Environment.ProcessId && process.SessionId > 0 && !process.HasExited)
                        found = true;
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                }
            }
        }

        return found;
    }
}
