using System.IO.Pipes;

namespace EduFocus.Infrastructure.ServiceControl;

/// <summary>
/// Accepts the EduFocus UI executable installed next to the service for full control,
/// and optionally allows the service executable itself strictly for read-only
/// <c>--health</c> diagnostics (<see cref="PipeClientAccess.ReadOnlyHealth"/>).
/// Standard users cannot open the pipe at all; this blocks an elevated process
/// using a different image from impersonating the UI (#220).
/// </summary>
public sealed class ExpectedProcessPipeClientVerifier : IPipeClientVerifier
{
    private readonly string _expectedImagePath;
    private readonly string? _readOnlyDiagnosticImagePath;

    public ExpectedProcessPipeClientVerifier(
        string expectedImagePath,
        string? readOnlyDiagnosticImagePath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedImagePath);
        _expectedImagePath = Path.GetFullPath(expectedImagePath);
        _readOnlyDiagnosticImagePath = string.IsNullOrWhiteSpace(readOnlyDiagnosticImagePath)
            ? null
            : Path.GetFullPath(readOnlyDiagnosticImagePath);
    }

    public bool IsAllowed(NamedPipeServerStream pipe, out string reason) =>
        Verify(pipe, out reason) == PipeClientAccess.FullControl;

    public PipeClientAccess Verify(NamedPipeServerStream pipe, out string reason)
    {
        ArgumentNullException.ThrowIfNull(pipe);

        if (!OperatingSystem.IsWindows())
        {
            reason = "named pipe identity checks require Windows";
            return PipeClientAccess.Denied;
        }

        var processId = WindowsProcessIdentity.GetClientProcessId(pipe);
        if (processId is null)
        {
            reason = "client process id is unavailable";
            return PipeClientAccess.Denied;
        }

        var imagePath = WindowsProcessIdentity.TryGetImagePath(processId.Value);
        if (imagePath is null)
        {
            reason = "client image path is unavailable";
            return PipeClientAccess.Denied;
        }

        if (WindowsProcessIdentity.PathsEqual(imagePath, _expectedImagePath))
        {
            reason = string.Empty;
            return PipeClientAccess.FullControl;
        }

        if (_readOnlyDiagnosticImagePath is not null
            && WindowsProcessIdentity.PathsEqual(imagePath, _readOnlyDiagnosticImagePath))
        {
            reason = string.Empty;
            return PipeClientAccess.ReadOnlyHealth;
        }

        reason = "client image path does not match EduFocus";
        return PipeClientAccess.Denied;
    }
}
