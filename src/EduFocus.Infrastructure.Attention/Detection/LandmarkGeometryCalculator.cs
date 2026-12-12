using EduFocus.Domain.Attention;
using OpenCvSharp;

namespace EduFocus.Infrastructure.Attention.Detection;

/// <summary>
/// Pure geometric feature calculator over 478 MediaPipe Face Mesh + Iris 3D landmarks (ADR-23 §3).
/// Kept stateless and separate from ONNX Runtime so synthetic landmark tests run deterministically.
/// </summary>
public static class LandmarkGeometryCalculator
{
    public const int RequiredLandmarkCount = 478;
    private const float MinReliableMeshConfidence = 0.65f;
    private const double DefaultMinReliableEar = 0.18;

    public static FaceMeshIrisExtractionResult Compute(
        ReadOnlySpan<Point3f> landmarks,
        float meshConfidence,
        double minReliableEar = DefaultMinReliableEar)
    {
        if (landmarks.Length < RequiredLandmarkCount)
        {
            throw new ArgumentException(
                $"Face Mesh + Iris geometry requires at least {RequiredLandmarkCount} landmarks, got {landmarks.Length}.",
                nameof(landmarks));
        }

        Span<Landmark> leftEye = stackalloc Landmark[6];
        var leftIndices = GazeAndFatigueMetrics.LeftEyeIndices;
        for (var i = 0; i < 6; i++)
            leftEye[i] = ToLandmark(landmarks[leftIndices[i]]);

        Span<Landmark> rightEye = stackalloc Landmark[6];
        var rightIndices = GazeAndFatigueMetrics.RightEyeIndices;
        for (var i = 0; i < 6; i++)
            rightEye[i] = ToLandmark(landmarks[rightIndices[i]]);

        Span<Landmark> innerMouth = stackalloc Landmark[8];
        var mouthIndices = GazeAndFatigueMetrics.InnerMouthIndices;
        for (var i = 0; i < 8; i++)
            innerMouth[i] = ToLandmark(landmarks[mouthIndices[i]]);

        var ear = GazeAndFatigueMetrics.ComputeMeanEyeAspectRatio(leftEye, rightEye);
        var mar = GazeAndFatigueMetrics.ComputeMouthAspectRatio(innerMouth);

        var leftIris = ToLandmark(landmarks[GazeAndFatigueMetrics.LeftIrisCenterIndex]);
        var rightIris = ToLandmark(landmarks[GazeAndFatigueMetrics.RightIrisCenterIndex]);

        // Pass (minReliableEar - 0.02) so GazeAndFatigueMetrics' +0.02 margin aligns cleanly with minReliableEar (0.18).
        var irisGaze = GazeAndFatigueMetrics.ComputeIrisGaze(
            leftEye,
            leftIris,
            rightEye,
            rightIris,
            currentEar: ear,
            earClosedThreshold: Math.Max(0.05, minReliableEar - 0.02));

        var gazeReliable = irisGaze.Reliable
            && ear >= minReliableEar
            && meshConfidence >= MinReliableMeshConfidence;

        var (signedYaw, signedPitch) = EstimateSignedHeadPose(landmarks);

        return new FaceMeshIrisExtractionResult(
            FacePresent: true,
            MeshConfidence: Math.Clamp(meshConfidence, 0f, 1f),
            EyeAspectRatio: ear,
            MouthAspectRatio: mar,
            GazeHorizontalRatio: gazeReliable ? irisGaze.HorizontalRatio : 0.0,
            GazeVerticalRatio: gazeReliable ? irisGaze.VerticalRatio : 0.0,
            GazeReliable: gazeReliable,
            SignedHeadYawRatio: signedYaw,
            SignedHeadPitchRatio: signedPitch);
    }

    private static (double? SignedYaw, double? SignedPitch) EstimateSignedHeadPose(ReadOnlySpan<Point3f> landmarks)
    {
        var leftOuter = landmarks[33];
        var rightOuter = landmarks[263];
        var noseTip = landmarks[1];
        var mouthLeft = landmarks[61];
        var mouthRight = landmarks[291];

        var eyeMidX = (leftOuter.X + rightOuter.X) * 0.5;
        var eyeMidY = (leftOuter.Y + rightOuter.Y) * 0.5;
        var interocular = Math.Sqrt(
            Math.Pow((double)rightOuter.X - leftOuter.X, 2) + Math.Pow((double)rightOuter.Y - leftOuter.Y, 2));
        var mouthMidY = (mouthLeft.Y + mouthRight.Y) * 0.5;
        var verticalSpan = Math.Abs(mouthMidY - eyeMidY);

        if (interocular <= 1e-3 || verticalSpan <= 1e-3)
            return (null, null);

        var signedYaw = (noseTip.X - eyeMidX) / interocular;
        var signedPitch = (noseTip.Y - (eyeMidY + 0.55 * verticalSpan)) / verticalSpan;
        return (signedYaw, signedPitch);
    }

    private static Landmark ToLandmark(Point3f pt) => new(pt.X, pt.Y);
}
