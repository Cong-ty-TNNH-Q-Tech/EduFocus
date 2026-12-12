using EduFocus.Domain.Attention;
using EduFocus.Ports.DTOs;

namespace EduFocus.Ports.Inbound;

/// <summary>
/// Short camera check/calibration run before monitoring starts (UC08, UC21, issues
/// #34, #184). Opens the camera, samples frames in memory, and disposes every frame
/// immediately without writing any pixels or landmarks to disk.
/// </summary>
public interface ICameraCheckUseCase
{
    Task<CameraHealthResult> RunAsync(
        CancellationToken cancellationToken = default,
        IProgress<CameraPreviewFrame>? preview = null);

    Task<GazeCalibrationCheckResult> CalibrateGazeCenterAsync(
        IProgress<CameraPreviewFrame>? preview = null,
        IProgress<int>? countdownSeconds = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new GazeCalibrationCheckResult(
            Succeeded: false,
            OffsetX: 0,
            OffsetY: 0,
            ValidSampleCount: 0,
            Message: "Thiết bị hiện tại chưa hỗ trợ hiệu chuẩn hướng nhìn."));
}
