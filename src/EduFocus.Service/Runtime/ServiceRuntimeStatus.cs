using EduFocus.Ports.DTOs;
using EduFocus.Ports.ServiceControl;
using EduFocus.UseCases.Protection;

namespace EduFocus.Service.Runtime;

/// <summary>
/// Process-wide start and health marker shared by the runtime and the command
/// handler so the UI handshake and <c>--health</c> report both the real service
/// start time and whether protection engine enforcement is healthy or degraded.
/// </summary>
public sealed class ServiceRuntimeStatus
{
    private readonly object _lock = new();
    private long _startedAtUtcTicks;
    private ServiceHealthState _health = ServiceHealthState.Starting;
    private string? _degradedReason;
    private Guid? _lastRemoteCommandId;
    private bool? _lastRemoteCommandEnabled;
    private DateTimeOffset? _lastRemoteCommandAtUtc;

    public DateTimeOffset? StartedAtUtc
    {
        get
        {
            var ticks = Interlocked.Read(ref _startedAtUtcTicks);
            return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
    }

    public ServiceHealthState Health
    {
        get
        {
            lock (_lock)
                return _health;
        }
    }

    public string? DegradedReason
    {
        get
        {
            lock (_lock)
                return _degradedReason;
        }
    }

    public void MarkStarted(
        DateTimeOffset startedAtUtc,
        ServiceHealthState health = ServiceHealthState.Healthy,
        string? degradedReason = null)
    {
        lock (_lock)
        {
            _health = health;
            _degradedReason = health == ServiceHealthState.Healthy ? null : degradedReason;
        }

        Interlocked.Exchange(ref _startedAtUtcTicks, startedAtUtc.UtcTicks);
    }

    public void UpdateHealth(ServiceHealthState health, string? degradedReason = null)
    {
        lock (_lock)
        {
            _health = health;
            _degradedReason = health == ServiceHealthState.Healthy ? null : degradedReason;
        }
    }

    public void RecordRemoteCommand(Guid commandId, bool enabled, DateTimeOffset appliedAtUtc)
    {
        if (commandId == Guid.Empty)
            return;

        lock (_lock)
        {
            _lastRemoteCommandId = commandId;
            _lastRemoteCommandEnabled = enabled;
            _lastRemoteCommandAtUtc = appliedAtUtc;
        }
    }

    public (Guid? CommandId, bool? Enabled, DateTimeOffset? AppliedAtUtc) GetLastRemoteCommand()
    {
        lock (_lock)
            return (_lastRemoteCommandId, _lastRemoteCommandEnabled, _lastRemoteCommandAtUtc);
    }

    public static (ServiceHealthState Health, string? Reason) EvaluateOperation(
        ProtectionOperationResult operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var hasApplyFailure = operation.Warnings.Contains(ProtectionService.EngineApplyWarning);
        if (hasApplyFailure
            || (operation.Status.IsEnabled
                && operation.Status.IsDegraded
                && operation.Status.ActiveSessionStartedAtUtc is null))
        {
            var reason = operation.Status.DegradedReason
                ?? (operation.Warnings.Count > 0
                    ? string.Join(" ", operation.Warnings)
                    : ProtectionService.EngineApplyWarning);
            return (ServiceHealthState.ProtectionFailed, reason);
        }

        if (operation.Status.IsDegraded || operation.Warnings.Count > 0)
        {
            var reason = operation.Status.DegradedReason
                ?? string.Join(" ", operation.Warnings);
            return (ServiceHealthState.Degraded, reason);
        }

        return (ServiceHealthState.Healthy, null);
    }
}
