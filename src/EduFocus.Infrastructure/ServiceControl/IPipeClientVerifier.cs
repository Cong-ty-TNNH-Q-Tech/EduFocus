using System.IO.Pipes;

namespace EduFocus.Infrastructure.ServiceControl;

public enum PipeClientAccess
{
    Denied = 0,
    ReadOnlyHealth = 1,
    FullControl = 2,
}

/// <summary>
/// Checks the process at the other end of a connected control pipe. The pipe
/// ACL already excludes standard users; this second check keeps an arbitrary
/// elevated process from issuing protection commands through the service.
/// </summary>
public interface IPipeClientVerifier
{
    bool IsAllowed(NamedPipeServerStream pipe, out string reason);

    PipeClientAccess Verify(NamedPipeServerStream pipe, out string reason) =>
        IsAllowed(pipe, out reason) ? PipeClientAccess.FullControl : PipeClientAccess.Denied;
}
