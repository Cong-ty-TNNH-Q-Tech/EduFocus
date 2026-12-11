using System.IO;
using System.Security;
using EduFocus.Ports.ServiceControl;
using Microsoft.Win32;

namespace EduFocus.WPF.Services;

/// <summary>
/// Reads the installer marker that puts protection under the Windows service.
/// When the registry marker is present, when the service control pipe is live,
/// or when reading the HKLM marker fails with an ACL/IO error (fail-safe), the
/// UI treats protection as service-managed so a second local protection owner
/// can never start alongside <c>EduFocus.Service</c>.
/// </summary>
public static class ServiceInstallationProbe
{
    public static bool IsServiceManaged() =>
        Evaluate(ReadRegistryServiceMode, IsServiceControlPipePresent);

    public static bool Evaluate(
        Func<int?> readRegistryServiceMode,
        Func<bool> isServiceControlPipePresent)
    {
        ArgumentNullException.ThrowIfNull(readRegistryServiceMode);
        ArgumentNullException.ThrowIfNull(isServiceControlPipePresent);

        int? marker;
        try
        {
            marker = readRegistryServiceMode();
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            // Fail-safe: if HKLM cannot be read due to ACL or transient registry IO error,
            // assume service-managed rather than spawning a duplicate local protection owner.
            return true;
        }

        if (marker == ServiceIdentity.ServiceModeEnabled)
            return true;

        try
        {
            return isServiceControlPipePresent();
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return true;
        }
    }

    private static int? ReadRegistryServiceMode()
    {
        using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = baseKey.OpenSubKey(ServiceIdentity.InstallRegistryPath);
        var value = key?.GetValue(ServiceIdentity.ServiceModeValueName);

        return value switch
        {
            int number => number,
            string text when int.TryParse(text, out var parsed) => parsed,
            _ => null
        };
    }

    private static bool IsServiceControlPipePresent() =>
        File.Exists(@"\\.\pipe\" + ServiceControlProtocol.PipeName);
}
