using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.Security;

namespace EduFocus.Service.Control;

/// <summary>
/// The service never receives a PIN: the UI authenticates the parent before it
/// sends a command. This authorizer opens a short-lived, async-local scope
/// around the three parent commands so no other service code path can enable
/// or disable protection by accident.
/// </summary>
public sealed class ServiceRequestAuthorizer : IParentAuthorizer
{
    private readonly AsyncLocal<int> _scopeDepth = new();
    private readonly AsyncLocal<RemoteCommandAuthorization?> _remoteCommand = new();

    public bool IsAuthenticated => _scopeDepth.Value > 0;

    public RemoteCommandAuthorization? CurrentRemoteCommand => _remoteCommand.Value;

    public void EnsureAuthorized(string operation)
    {
        if (_scopeDepth.Value == 0)
            throw new ParentAuthorizationException(operation);
    }

    public void RecordActivity()
    {
    }

    public void Lock()
    {
    }

    public IDisposable BeginAuthorizedCommand() => new Scope(this, remote: null);

    public IDisposable BeginRemoteCommand(Guid commandId, Guid requestedByDeviceId)
    {
        if (commandId == Guid.Empty)
            throw new ArgumentException("CommandId cannot be empty.", nameof(commandId));
        if (requestedByDeviceId == Guid.Empty)
            throw new ArgumentException("RequestedByDeviceId cannot be empty.", nameof(requestedByDeviceId));

        return new Scope(this, new RemoteCommandAuthorization(commandId, requestedByDeviceId));
    }

    private sealed class Scope : IDisposable
    {
        private readonly ServiceRequestAuthorizer _owner;
        private readonly RemoteCommandAuthorization? _previousRemote;
        private bool _disposed;

        public Scope(ServiceRequestAuthorizer owner, RemoteCommandAuthorization? remote)
        {
            _owner = owner;
            _previousRemote = _owner._remoteCommand.Value;
            _owner._scopeDepth.Value++;
            _owner._remoteCommand.Value = remote ?? _previousRemote;
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            _owner._remoteCommand.Value = _previousRemote;
            _owner._scopeDepth.Value--;
        }
    }
}
