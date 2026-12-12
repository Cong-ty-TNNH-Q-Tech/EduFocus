using EduFocus.Infrastructure.Attention.Detection;
using FluentAssertions;
using OpenCvSharp;
using Xunit;

namespace EduFocus.Infrastructure.Tests;

public sealed class LandmarkGeometryCalculatorTests
{
    [Fact]
    public void Compute_extracts_open_and_closed_ear_yawn_mar_and_iris_gaze_from_478_synthetic_landmarks()
    {
        var openFrontal = BuildSyntheticMesh(
            eyeHalfVertical: 3.0f,
            irisOffsetRatioX: 0.0f,
            irisOffsetRatioY: 0.0f,
            mouthHalfVertical: 1.5f);

        var openResult = LandmarkGeometryCalculator.Compute(openFrontal, meshConfidence: 0.94f);

        openResult.FacePresent.Should().BeTrue();
        openResult.EyeAspectRatio.Should().BeApproximately(0.30, 1e-3);
        openResult.MouthAspectRatio.Should().BeApproximately(0.10, 1e-3);
        openResult.GazeReliable.Should().BeTrue();
        openResult.GazeHorizontalRatio.Should().BeApproximately(0.0, 1e-3);
        openResult.GazeVerticalRatio.Should().BeApproximately(0.0, 1e-3);

        // Eyes closed (EAR = 0.08 < 0.18) -> GazeReliable becomes false
        var closedMesh = BuildSyntheticMesh(
            eyeHalfVertical: 0.8f,
            irisOffsetRatioX: 0.25f,
            irisOffsetRatioY: 0.20f,
            mouthHalfVertical: 1.5f);

        var closedResult = LandmarkGeometryCalculator.Compute(closedMesh, meshConfidence: 0.92f);
        closedResult.EyeAspectRatio.Should().BeApproximately(0.08, 1e-3);
        closedResult.GazeReliable.Should().BeFalse();

        // Low mesh confidence (< 0.65) -> GazeReliable becomes false even if eyes appear open
        var lowConfResult = LandmarkGeometryCalculator.Compute(openFrontal, meshConfidence: 0.55f);
        lowConfResult.GazeReliable.Should().BeFalse();

        // Diverted gaze right (+0.30) and down (+0.28) with wide yawn (mouthHalfVertical = 10.5 -> MAR = 0.70)
        var divertedYawning = BuildSyntheticMesh(
            eyeHalfVertical: 3.0f,
            irisOffsetRatioX: 0.30f,
            irisOffsetRatioY: 0.28f,
            mouthHalfVertical: 10.5f);

        var divertedResult = LandmarkGeometryCalculator.Compute(divertedYawning, meshConfidence: 0.95f);
        divertedResult.GazeReliable.Should().BeTrue();
        divertedResult.GazeHorizontalRatio.Should().BeApproximately(0.30, 1e-3);
        divertedResult.GazeVerticalRatio.Should().BeApproximately(0.28, 1e-3);
        divertedResult.MouthAspectRatio.Should().BeApproximately(0.70, 1e-3);
    }

    [Fact]
    public void Compute_rejects_arrays_with_fewer_than_478_landmarks()
    {
        var shortSpan = new Point3f[468];

        var act = () => LandmarkGeometryCalculator.Compute(shortSpan, meshConfidence: 0.9f);

        act.Should().Throw<ArgumentException>();
    }

    private static Point3f[] BuildSyntheticMesh(
        float eyeHalfVertical,
        float irisOffsetRatioX,
        float irisOffsetRatioY,
        float mouthHalfVertical)
    {
        var pts = new Point3f[LandmarkGeometryCalculator.RequiredLandmarkCount];

        // Anatomical head anchors: outer eye corners 33 & 263, nose tip 1, mouth corners 61 & 291
        pts[1] = new Point3f(100, 110, 0);
        pts[61] = new Point3f(85, 140, 0);
        pts[291] = new Point3f(115, 140, 0);

        // Left eye [33, 160, 158, 133, 153, 144]: width = 20 (60..80), center Y = 80
        pts[33] = new Point3f(60, 80, 0);
        pts[160] = new Point3f(66, 80 - eyeHalfVertical, 0);
        pts[158] = new Point3f(74, 80 - eyeHalfVertical, 0);
        pts[133] = new Point3f(80, 80, 0);
        pts[153] = new Point3f(74, 80 + eyeHalfVertical, 0);
        pts[144] = new Point3f(66, 80 + eyeHalfVertical, 0);

        // Right eye [362, 385, 387, 263, 373, 380]: width = 20 (120..140), center Y = 80
        pts[362] = new Point3f(120, 80, 0);
        pts[385] = new Point3f(126, 80 - eyeHalfVertical, 0);
        pts[387] = new Point3f(134, 80 - eyeHalfVertical, 0);
        pts[263] = new Point3f(140, 80, 0);
        pts[373] = new Point3f(134, 80 + eyeHalfVertical, 0);
        pts[380] = new Point3f(126, 80 + eyeHalfVertical, 0);

        var lidSpan = Math.Max(1.0f, 2.0f * eyeHalfVertical);
        pts[468] = new Point3f(
            60 + (0.5f + irisOffsetRatioX) * 20.0f,
            (80 - eyeHalfVertical) + (0.5f + irisOffsetRatioY) * lidSpan,
            0);
        pts[473] = new Point3f(
            120 + (0.5f + irisOffsetRatioX) * 20.0f,
            (80 - eyeHalfVertical) + (0.5f + irisOffsetRatioY) * lidSpan,
            0);

        // Inner mouth [78, 81, 13, 311, 308, 402, 14, 178]: width = 30 (85..115), center Y = 140
        pts[78] = new Point3f(85, 140, 0);
        pts[81] = new Point3f(93, 140 - mouthHalfVertical, 0);
        pts[13] = new Point3f(100, 140 - mouthHalfVertical, 0);
        pts[311] = new Point3f(107, 140 - mouthHalfVertical, 0);
        pts[308] = new Point3f(115, 140, 0);
        pts[402] = new Point3f(107, 140 + mouthHalfVertical, 0);
        pts[14] = new Point3f(100, 140 + mouthHalfVertical, 0);
        pts[178] = new Point3f(93, 140 + mouthHalfVertical, 0);

        return pts;
    }
}
