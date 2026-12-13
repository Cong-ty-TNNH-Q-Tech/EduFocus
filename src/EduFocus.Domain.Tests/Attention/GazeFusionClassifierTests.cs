using EduFocus.Domain.Attention;
using FluentAssertions;
using Xunit;

namespace EduFocus.Domain.Tests.Attention;

public sealed class GazeFusionClassifierTests
{
    private static readonly AttentionThresholds DefaultThresholds = new();

    private static FaceObservation CreateGazeObservation(
        double signedYaw,
        double signedPitch,
        double gazeX,
        double gazeY,
        bool gazeReliable = true) => new(
        CameraAvailable: true,
        FacePresent: true,
        FaceCount: 1,
        Confidence: 0.94f,
        X: 180,
        Y: 140,
        Width: 220,
        Height: 220,
        RightEye: new Landmark(250, 210),
        LeftEye: new Landmark(330, 210),
        Nose: new Landmark(290, 255),
        RightMouth: new Landmark(260, 295),
        LeftMouth: new Landmark(320, 295),
        EyeCount: 2,
        HeadYawRatio: Math.Abs(signedYaw),
        HeadPitchRatio: Math.Abs(signedPitch),
        LandmarksAvailable: true,
        EyeAspectRatio: 0.28,
        GazeHorizontalRatio: gazeX,
        GazeVerticalRatio: gazeY,
        GazeReliable: gazeReliable,
        SignedHeadYawRatio: signedYaw,
        SignedHeadPitchRatio: signedPitch);

    [Fact]
    public void Frontal_head_with_strong_horizontal_eye_diversion_is_classified_as_gaze_off_screen_horizontal()
    {
        // Head straight (0.05), eyes diverted right (0.26) -> |0.05 + 1.35 * 0.26| = 0.401 > 0.34
        var obs = CreateGazeObservation(signedYaw: 0.05, signedPitch: 0.02, gazeX: 0.26, gazeY: 0.0);

        var result = AttentionClassifier.Classify(obs, luminance: 120, DefaultThresholds);

        result.State.Should().Be(RawAttentionState.Distracted);
        result.Reason.Should().Be(AttentionReasons.GazeOffScreenHorizontal);
    }

    [Fact]
    public void Frontal_head_with_downward_phone_gaze_is_distracted_unless_note_taking_mode_is_enabled()
    {
        // Head slightly pitched down (0.12) + downward iris gaze (0.28) -> 0.12 + 1.25 * 0.28 = 0.47 > 0.42
        var obs = CreateGazeObservation(signedYaw: 0.02, signedPitch: 0.12, gazeX: 0.0, gazeY: 0.28);

        var strictResult = AttentionClassifier.Classify(obs, luminance: 120, DefaultThresholds);
        strictResult.State.Should().Be(RawAttentionState.Distracted);
        strictResult.Reason.Should().Be(AttentionReasons.GazeDownOffScreen);

        var noteTakingThresholds = DefaultThresholds with { AllowNoteTakingDownGaze = true };
        var noteTakingResult = AttentionClassifier.Classify(obs, luminance: 120, noteTakingThresholds);
        noteTakingResult.State.Should().Be(RawAttentionState.Focused);
    }

    [Fact]
    public void Slightly_turned_head_compensated_by_opposite_eye_gaze_stays_focused()
    {
        // Head turned +0.33 (> YawRatio 0.30), but eyes look back -0.15 toward monitor:
        // |0.33 + 1.35 * (-0.15)| = |0.1275| <= 0.28 -> Focused ("gaze-compensated-frontal")
        var obs = CreateGazeObservation(signedYaw: 0.33, signedPitch: 0.04, gazeX: -0.15, gazeY: 0.0);

        var result = AttentionClassifier.Classify(obs, luminance: 120, DefaultThresholds);

        result.State.Should().Be(RawAttentionState.Focused);
        result.Reason.Should().Be(AttentionReasons.GazeCompensatedFrontal);
    }

    [Fact]
    public void Three_second_gaze_calibration_offset_eliminates_off_center_webcam_bias()
    {
        // External webcam mounted to the side produces a constant +0.20 horizontal gaze offset when looking center.
        var calibrationSamples = new (double GazeX, double GazeY, bool Reliable)[]
        {
            (0.20, -0.08, true),
            (0.21, -0.07, true),
            (0.19, -0.08, true),
            (0.20, -0.09, true),
            (0.49, 0.45, false), // unreliable blink frame ignored
        };

        var calibration = GazeAndFatigueMetrics.ComputeCalibrationOffset(calibrationSamples);
        calibration.Succeeded.Should().BeTrue();
        calibration.OffsetX.Should().BeApproximately(0.20, 1e-4);
        calibration.OffsetY.Should().BeApproximately(-0.08, 1e-4);

        var obsAtScreenCenter = CreateGazeObservation(
            signedYaw: 0.08,
            signedPitch: 0.03,
            gazeX: 0.22,
            gazeY: -0.07);

        // Without calibration: |0.08 + 1.35 * 0.22| = 0.377 > 0.34 -> false Distracted
        AttentionClassifier.Classify(obsAtScreenCenter, 120, DefaultThresholds)
            .State.Should().Be(RawAttentionState.Distracted);

        // With 3s calibration applied: |0.08 + 1.35 * (0.22 - 0.20)| = 0.107 <= 0.34 -> Focused
        var calibratedThresholds = DefaultThresholds with
        {
            GazeCalibrationOffsetX = calibration.OffsetX,
            GazeCalibrationOffsetY = calibration.OffsetY,
        };
        var calibratedResult = AttentionClassifier.Classify(obsAtScreenCenter, 120, calibratedThresholds);
        calibratedResult.State.Should().Be(RawAttentionState.Focused);
    }

    [Fact]
    public void ComputeIrisGaze_projects_both_eyes_with_consistent_horizontal_and_vertical_sign()
    {
        var leftEye = new Landmark[]
        {
            new(100, 100), // outer (left in image)
            new(110, 94),
            new(120, 94),
            new(130, 100), // inner (right in image)
            new(120, 106),
            new(110, 106),
        };
        var rightEye = new Landmark[]
        {
            new(170, 100), // inner (left in image)
            new(180, 94),
            new(190, 94),
            new(200, 100), // outer (right in image)
            new(190, 106),
            new(180, 106),
        };

        // Both irises shifted +X (75% toward right corner) and downward (75% toward lower lid)
        var gaze = GazeAndFatigueMetrics.ComputeIrisGaze(
            leftEye,
            new Landmark(122.5f, 103f),
            rightEye,
            new Landmark(192.5f, 103f),
            currentEar: 0.30,
            earClosedThreshold: 0.19);

        gaze.Reliable.Should().BeTrue();
        gaze.HorizontalRatio.Should().BeApproximately(0.25, 1e-3);
        gaze.VerticalRatio.Should().BeApproximately(0.25, 1e-3);

        // When EAR is near/below closed threshold, gaze is marked unreliable
        var blinkingGaze = GazeAndFatigueMetrics.ComputeIrisGaze(
            leftEye,
            new Landmark(122.5f, 103f),
            rightEye,
            new Landmark(192.5f, 103f),
            currentEar: 0.20,
            earClosedThreshold: 0.19);

        blinkingGaze.Reliable.Should().BeFalse();
    }

    [Fact]
    public void Calibrated_side_and_tall_monitor_webcam_with_large_head_pitch_and_yaw_stays_focused_at_screen_center()
    {
        // External webcam mounted high and to the side: signedYaw = +0.36 (> 0.30), signedPitch = -0.40 (|pitch| > 0.35),
        // iris gazeX = +0.05, gazeY = -0.02 while student looks directly at screen center.
        var obs = CreateGazeObservation(signedYaw: 0.36, signedPitch: -0.40, gazeX: 0.05, gazeY: -0.02);

        AttentionClassifier.Classify(obs, luminance: 120, DefaultThresholds)
            .State.Should().Be(RawAttentionState.Distracted);

        var combinedNeutralX = 0.05 + (0.36 / DefaultThresholds.GazeHorizontalWeight);
        var combinedNeutralY = -0.02 + (-0.40 / DefaultThresholds.GazeVerticalWeight);
        var cal = GazeAndFatigueMetrics.ComputeCalibrationOffset(
        [
            (combinedNeutralX, combinedNeutralY, true),
            (combinedNeutralX, combinedNeutralY, true),
            (combinedNeutralX, combinedNeutralY, true),
        ]);

        cal.Succeeded.Should().BeTrue();
        var calibrated = DefaultThresholds with
        {
            GazeCalibrationOffsetX = cal.OffsetX,
            GazeCalibrationOffsetY = cal.OffsetY,
        };

        var result = AttentionClassifier.Classify(obs, luminance: 120, calibrated);
        result.State.Should().Be(RawAttentionState.Focused);

        // Looking strongly down at phone below the calibrated monitor still triggers GazeDownOffScreen!
        var phoneDownObs = CreateGazeObservation(signedYaw: 0.36, signedPitch: 0.05, gazeX: 0.05, gazeY: 0.12);
        var phoneResult = AttentionClassifier.Classify(phoneDownObs, luminance: 120, calibrated);
        phoneResult.State.Should().Be(RawAttentionState.Distracted);
        phoneResult.Reason.Should().Be(AttentionReasons.GazeDownOffScreen);
    }
}
