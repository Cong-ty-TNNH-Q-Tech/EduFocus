namespace EduFocus.Ports.Outbound.Services;

/// <summary>
/// Parent Mode gate for sensitive use cases (system architecture §9.2).
/// Implementations must reject expired sessions and refresh activity time.
/// </summary>
public sealed record RemoteCommandAuthorization(
    Guid CommandId,
    Guid RequestedByDeviceId);

public interface IParentAuthorizer
{
    bool IsAuthenticated { get; }

    RemoteCommandAuthorization? CurrentRemoteCommand => null;

    void EnsureAuthorized(string operation);

    void RecordActivity();

    void Lock();

    /// <summary>
    /// Enters a temporary scope for an authorized operation (such as downloading
    /// an update) that prevents idle timeout expiration while active.
    /// Returns null if the session is not currently authenticated.
    /// </summary>
    IDisposable? BeginActiveScope() => null;

    /// <summary>
    /// Opens an async-local authorization scope strictly for executing a single
    /// cloud-verified remote protection command without unlocking local Parent Mode.
    /// </summary>
    IDisposable BeginRemoteCommand(Guid commandId, Guid requestedByDeviceId) =>
        throw new NotSupportedException("Remote command authorization is not supported by this authorizer.");
}
