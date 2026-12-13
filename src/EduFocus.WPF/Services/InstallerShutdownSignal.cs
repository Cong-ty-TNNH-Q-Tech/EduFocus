using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.WPF.Services;

/// <summary>
/// Cross-session installer shutdown channel backed by a kernel event whose DACL
/// grants <see cref="EventWaitHandleRights.Modify"/> exclusively to
/// <c>NT AUTHORITY\SYSTEM</c> and <c>BUILTIN\Administrators</c>. Standard
/// non-elevated users can wait (<see cref="EventWaitHandleRights.Synchronize"/>)
/// inside the running WPF host, while any unprivileged attempt to signal the
/// event is rejected by the OS kernel with <see cref="UnauthorizedAccessException"/>.
/// </summary>
public static class InstallerShutdownSignal
{
    public static IDisposable? TryCreateListener(
        Action onShutdownSignaled,
        string eventName = WatchdogNames.InstallerShutdownEvent)
    {
        ArgumentNullException.ThrowIfNull(onShutdownSignaled);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);

        try
        {
            var security = BuildRestrictedSecurity();
            EventWaitHandle eventHandle;
            try
            {
                eventHandle = EventWaitHandleAcl.Create(
                    initialState: false,
                    mode: EventResetMode.ManualReset,
                    name: eventName,
                    createdNew: out _,
                    eventSecurity: security);
            }
            catch (UnauthorizedAccessException)
            {
                // Another EduFocus process (UI or watchdog) already created the
                // kernel event with Synchronize-only rights for the standard user.
                eventHandle = EventWaitHandleAcl.OpenExisting(
                    eventName,
                    EventWaitHandleRights.Synchronize);
            }

            return new ListenerSubscription(eventHandle, onShutdownSignaled);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            return null;
        }
    }

    public static bool TrySignal(string eventName = WatchdogNames.InstallerShutdownEvent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);

        try
        {
            using var handle = EventWaitHandleAcl.OpenExisting(
                eventName,
                EventWaitHandleRights.Modify);
            return handle.Set();
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
    }

    public static EventWaitHandleSecurity BuildRestrictedSecurity()
    {
        var security = new EventWaitHandleSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);

        var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var adminSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);

        security.AddAccessRule(new EventWaitHandleAccessRule(
            systemSid,
            EventWaitHandleRights.FullControl,
            AccessControlType.Allow));
        security.AddAccessRule(new EventWaitHandleAccessRule(
            adminSid,
            EventWaitHandleRights.FullControl,
            AccessControlType.Allow));

        using var identity = WindowsIdentity.GetCurrent();
        if (identity.User is { } currentUserSid
            && !currentUserSid.Equals(systemSid)
            && !currentUserSid.Equals(adminSid))
        {
            security.AddAccessRule(new EventWaitHandleAccessRule(
                currentUserSid,
                EventWaitHandleRights.Synchronize,
                AccessControlType.Allow));
        }

        return security;
    }

    private sealed class ListenerSubscription : IDisposable
    {
        private readonly EventWaitHandle _eventHandle;
        private readonly RegisteredWaitHandle _registeredWait;
        private int _disposed;

        public ListenerSubscription(EventWaitHandle eventHandle, Action callback)
        {
            _eventHandle = eventHandle;
            _registeredWait = ThreadPool.RegisterWaitForSingleObject(
                eventHandle,
                static (state, timedOut) =>
                {
                    if (!timedOut && state is Action action)
                    {
                        action();
                    }
                },
                callback,
                Timeout.Infinite,
                executeOnlyOnce: true);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;

            using var waitDisposed = new ManualResetEvent(false);
            if (_registeredWait.Unregister(waitDisposed))
            {
                waitDisposed.WaitOne(TimeSpan.FromSeconds(1));
            }

            _eventHandle.Dispose();
        }
    }
}
