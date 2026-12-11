using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.Protection;

namespace EduFocus.UseCases.Tests.TestSupport;

internal sealed class FakeProtectionEngine : IProtectionEnginePort
{
    public int ApplyCount { get; private set; }

    public int RemoveCount { get; private set; }

    public int ReconcileCount { get; private set; }

    public bool? LastReconcileActive { get; private set; }

    public bool ThrowOnApply { get; set; }

    public bool ThrowOnRemove { get; set; }

    public bool LeavePartiallyActiveOnRemoveFailure { get; set; }

    public bool ThrowOnReconcile { get; set; }

    public TaskCompletionSource? ApplyGate { get; set; }

    public IReadOnlyList<string> Warnings { get; set; } = [];

    public bool? IsActive { get; set; }

    public bool IsPartiallyActive { get; set; }

    public async Task<IReadOnlyList<string>> ApplyAsync(CancellationToken cancellationToken = default)
    {
        ApplyCount++;

        if (ApplyGate is { } gate)
            await gate.Task;

        if (ThrowOnApply)
        {
            if (!IsPartiallyActive)
                IsActive = false;
            throw new ProtectionEngineException("apply", "Blocking adapter failed.");
        }

        IsActive = true;
        IsPartiallyActive = false;
        return Warnings;
    }

    public Task<IReadOnlyList<string>> RemoveAsync(CancellationToken cancellationToken = default)
    {
        RemoveCount++;

        if (ThrowOnRemove)
        {
            if (LeavePartiallyActiveOnRemoveFailure)
            {
                IsActive = true;
                IsPartiallyActive = true;
            }

            throw new ProtectionEngineException("remove", "Blocking adapter failed.");
        }

        IsActive = false;
        IsPartiallyActive = false;
        return Task.FromResult(Warnings);
    }

    public Task<IReadOnlyList<string>> ReconcileAsync(
        bool shouldBeActive,
        CancellationToken cancellationToken = default)
    {
        ReconcileCount++;
        LastReconcileActive = shouldBeActive;

        if (ThrowOnReconcile)
        {
            if (shouldBeActive)
                IsActive = false;
            throw new ProtectionEngineException("reconcile", "Blocking adapter failed.");
        }

        IsActive = shouldBeActive;
        IsPartiallyActive = false;
        return Task.FromResult(Warnings);
    }
}
