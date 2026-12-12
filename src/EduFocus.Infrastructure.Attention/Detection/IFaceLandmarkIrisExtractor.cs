using OpenCvSharp;

namespace EduFocus.Infrastructure.Attention.Detection;

public sealed record FaceMeshIrisExtractionResult(
    bool FacePresent,
    float MeshConfidence,
    double EyeAspectRatio,
    double MouthAspectRatio,
    double GazeHorizontalRatio,
    double GazeVerticalRatio,
    bool GazeReliable,
    double? SignedHeadYawRatio = null,
    double? SignedHeadPitchRatio = null);

/// <summary>
/// Stage-2 Face Mesh + Iris scalar extractor (478 transient landmarks in RAM -> scalar EAR/MAR/Gaze).
/// Implementations must dispose and zero all intermediate pixel/landmark buffers before returning (INV-VIS-01).
/// </summary>
public interface IFaceLandmarkIrisExtractor : IDisposable
{
    string ModelInfo { get; }

    long LoadMs { get; }

    FaceMeshIrisExtractionResult? Extract(Mat bgrFrame, Rect faceRoi);
}
