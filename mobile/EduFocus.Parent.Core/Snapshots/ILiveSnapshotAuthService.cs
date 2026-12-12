namespace EduFocus.Parent.Core.Snapshots;

/// <summary>
/// OS-level biometric / device-credential gate required on EVERY live snapshot
/// capture request (<c>ADR-24 §3.4</c>, <c>INV-SNAP-02</c>). Prevents an unlocked
/// phone left unattended from being used to view the student's screen or webcam.
/// </summary>
public interface ILiveSnapshotAuthService
{
    Task<bool> AuthorizeSnapshotAsync(
        string desktopName,
        CancellationToken cancellationToken = default);
}
