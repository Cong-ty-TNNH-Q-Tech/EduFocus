using EduFocus.Ports.DTOs;

namespace EduFocus.Ports.Outbound.Services;

/// <summary>
/// Captures a downscaled JPEG snapshot of the active interactive desktop purely
/// in RAM (<c>ADR-24 §3.3</c>). Implementations must never write temporary files
/// to disk.
/// </summary>
public interface IScreenSnapshotPort
{
    Task<ScreenSnapshotCaptureResult> CaptureScreenJpegAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Encodes a single in-memory <see cref="CameraFrame"/> into a downscaled JPEG
/// byte array (<c>&lt;= 640x480</c>, quality ~72) purely in RAM and zeroes transient
/// pixel copies.
/// </summary>
public interface ICameraSnapshotEncoderPort
{
    WebcamSnapshotJpegResult EncodeFrameToJpeg(CameraFrame frame);
}
