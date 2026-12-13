using EduFocus.Domain.Attention;
using EduFocus.Ports.Outbound.Services;
using OpenCvSharp;

namespace EduFocus.Infrastructure.Attention.Detection;

/// <summary>
/// Two-stage CPU/RAM detector (ADR-23 §2):
/// Stage 1 locates the primary face via YuNet; Stage 2 crops a +20% padded face ROI
/// and runs FaceMesh + Iris (478 landmarks) to enrich scalar EAR, MAR, and Iris Gaze ratios.
/// Degrades gracefully to Stage 1 without interrupting the study session if Stage 2 is unavailable or faults.
/// </summary>
public sealed class TwoStageFaceAndGazeDetector : IFaceDetector
{
    public const double RoiPaddingRatio = 0.20;

    private readonly IFaceDetector _stage1;
    private readonly IAppLogger? _logger;
    private readonly Func<bool>? _isSecondStageAllowed;
    private readonly object _gate = new();
    private IFaceLandmarkIrisExtractor? _stage2;
    private int _runtimeFallbackWarningLogged;
    private bool _disposed;

    public TwoStageFaceAndGazeDetector(
        IFaceDetector stage1,
        IFaceLandmarkIrisExtractor? stage2,
        IAppLogger? logger = null,
        Func<bool>? isSecondStageAllowed = null)
    {
        _stage1 = stage1 ?? throw new ArgumentNullException(nameof(stage1));
        _stage2 = stage2;
        _logger = logger;
        _isSecondStageAllowed = isSecondStageAllowed;
    }

    public string Name => Capabilities == AttentionCapabilities.EyeGazeAndYawn
        ? $"{_stage1.Name}+facemesh-iris"
        : _stage1.Name;

    public string Model => _stage2 is { } s2
        ? $"{_stage1.Model} + {s2.ModelInfo}"
        : _stage1.Model;

    public long LoadMs => _stage1.LoadMs + (_stage2?.LoadMs ?? 0);

    public AttentionCapabilities Capabilities
    {
        get
        {
            lock (_gate)
            {
                if (_disposed || _stage2 is null)
                    return AttentionCapabilities.BasicHeadPoseOnly;

                return (_isSecondStageAllowed?.Invoke() ?? true)
                    ? AttentionCapabilities.EyeGazeAndYawn
                    : AttentionCapabilities.BasicHeadPoseOnly;
            }
        }
    }

    public FaceObservation Detect(Mat bgrFrame)
    {
        ArgumentNullException.ThrowIfNull(bgrFrame);

        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            var stage1Result = _stage1.Detect(bgrFrame);
            if (!stage1Result.FacePresent || _stage2 is null || !(_isSecondStageAllowed?.Invoke() ?? true))
                return stage1Result;

            try
            {
                var roi = ComputePaddedFaceRoi(stage1Result, bgrFrame.Width, bgrFrame.Height, RoiPaddingRatio);
                var mesh = _stage2.Extract(bgrFrame, roi);
                if (mesh is null || !mesh.FacePresent)
                    return stage1Result;

                var signedYaw = mesh.SignedHeadYawRatio ?? stage1Result.SignedHeadYawRatio ?? stage1Result.HeadYawRatio;
                var signedPitch = mesh.SignedHeadPitchRatio ?? stage1Result.SignedHeadPitchRatio ?? stage1Result.HeadPitchRatio;

                return stage1Result with
                {
                    HeadYawRatio = Math.Abs(signedYaw),
                    HeadPitchRatio = Math.Abs(signedPitch),
                    SignedHeadYawRatio = signedYaw,
                    SignedHeadPitchRatio = signedPitch,
                    EyeAspectRatio = mesh.EyeAspectRatio,
                    MouthAspectRatio = mesh.MouthAspectRatio,
                    GazeHorizontalRatio = mesh.GazeHorizontalRatio,
                    GazeVerticalRatio = mesh.GazeVerticalRatio,
                    GazeReliable = mesh.GazeReliable,
                    MouthConfidence = mesh.MeshConfidence,
                };
            }
            catch (Exception ex)
            {
                var failedStage2 = _stage2;
                _stage2 = null;
                failedStage2?.Dispose();

                if (Interlocked.CompareExchange(ref _runtimeFallbackWarningLogged, 1, 0) == 0)
                {
                    _logger?.Warning(
                        LogCategories.Attention,
                        $"Stage-2 FaceMeshIris inference failed ({ex.GetType().Name}); falling back to Stage-1 head-pose detection.");
                }

                return stage1Result;
            }
        }
    }

    public static Rect ComputePaddedFaceRoi(
        FaceObservation face,
        int frameWidth,
        int frameHeight,
        double paddingRatio = RoiPaddingRatio)
    {
        var side = Math.Max(face.Width, face.Height) * (1.0 + (2.0 * paddingRatio));
        var halfSide = side * 0.5;
        var centerX = face.X + (face.Width * 0.5);
        var centerY = face.Y + (face.Height * 0.5);

        var left = Math.Max(0, (int)Math.Floor(centerX - halfSide));
        var top = Math.Max(0, (int)Math.Floor(centerY - halfSide));
        var right = Math.Min(frameWidth, (int)Math.Ceiling(centerX + halfSide));
        var bottom = Math.Min(frameHeight, (int)Math.Ceiling(centerY + halfSide));

        return new Rect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
    }

    public void Dispose()
    {
        IFaceLandmarkIrisExtractor? stage2;
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            stage2 = _stage2;
            _stage2 = null;
            _stage1.Dispose();
        }

        stage2?.Dispose();
    }
}
