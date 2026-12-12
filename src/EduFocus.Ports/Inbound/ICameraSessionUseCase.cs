using EduFocus.Ports.DTOs;

namespace EduFocus.Ports.Inbound;

/// <summary>
/// Supervises one camera session: selects the stored or default device, opens
/// and closes it, reports unavailable states (permission, busy, disconnected)
/// and retries with backoff. The attention pipeline captures frames through
/// this use case; callers must dispose each frame immediately after processing.
/// </summary>
public interface ICameraSessionUseCase
{
    CameraSessionState State { get; }

    string? ActiveDeviceId { get; }

    CameraFailureKind LastFailure { get; }

    /// <summary>
    /// True when the stored device was missing and the default camera was used
    /// instead, so the parent is told to pick the device again.
    /// </summary>
    bool StoredDeviceSubstituted { get; }

    IReadOnlyList<CameraDeviceInfo> Devices { get; }

    event EventHandler? StateChanged;

    Task<CameraOpenResult> StartAsync(CancellationToken cancellationToken = default);

    Task StopAsync(CancellationToken cancellationToken = default);

    Task<CameraCaptureResult> CaptureAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Captures a single frame on demand for an opt-in live snapshot without
    /// disrupting an active monitoring session or interfering with an online
    /// class if another app currently holds the webcam (<c>ADR-24 §3.3</c>).
    /// </summary>
    Task<CameraCaptureResult> CaptureSingleSnapshotAsync(CancellationToken cancellationToken = default) =>
        CaptureAsync(cancellationToken);

    Task<IReadOnlyList<CameraDeviceInfo>> RefreshDevicesAsync(CancellationToken cancellationToken = default);
}
