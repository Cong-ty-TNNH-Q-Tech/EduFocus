using EduFocus.Domain.Attention;
using FluentAssertions;
using Xunit;

namespace EduFocus.Domain.Tests.Attention;

public sealed class AdaptiveEarAndPerclosTests
{
    private static readonly AttentionThresholds DefaultThresholds = new();
    private static readonly DateTimeOffset T0 = new(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);

    private static FaceObservation CreateFace(
        double? ear,
        float confidence = 0.92f,
        double headYaw = 0.05) => new(
        CameraAvailable: true,
        FacePresent: true,
        FaceCount: 1,
        Confidence: confidence,
        X: 200,
        Y: 150,
        Width: 200,
        Height: 200,
        RightEye: new Landmark(270, 220),
        LeftEye: new Landmark(330, 220),
        Nose: new Landmark(300, 260),
        RightMouth: new Landmark(275, 300),
        LeftMouth: new Landmark(325, 300),
        EyeCount: 2,
        HeadYawRatio: Math.Abs(headYaw),
        HeadPitchRatio: 0.04,
        LandmarksAvailable: true,
        EyeAspectRatio: ear,
        SignedHeadYawRatio: headYaw);

    [Fact]
    public void ComputeEyeAspectRatio_returns_expected_ratio_for_open_and_closed_eye_landmarks()
    {
        // Horizontal span = 10; vertical spans = 3 and 3 -> EAR = (3 + 3) / (2 * 10) = 0.30
        Span<Landmark> openEye =
        [
            new Landmark(0, 0),
            new Landmark(3, -1.5f),
            new Landmark(7, -1.5f),
            new Landmark(10, 0),
            new Landmark(7, 1.5f),
            new Landmark(3, 1.5f),
        ];

        Span<Landmark> closedEye =
        [
            new Landmark(0, 0),
            new Landmark(3, -0.4f),
            new Landmark(7, -0.4f),
            new Landmark(10, 0),
            new Landmark(7, 0.4f),
            new Landmark(3, 0.4f),
        ];

        var openEar = GazeAndFatigueMetrics.ComputeEyeAspectRatio(openEye);
        var closedEar = GazeAndFatigueMetrics.ComputeEyeAspectRatio(closedEye);
        var meanEar = GazeAndFatigueMetrics.ComputeMeanEyeAspectRatio(openEye, closedEye);

        openEar.Should().BeApproximately(0.30, 1e-4);
        closedEar.Should().BeApproximately(0.08, 1e-4);
        meanEar.Should().BeApproximately(0.19, 1e-4);
    }

    [Fact]
    public void AdaptiveEarBaseline_uses_default_until_ten_samples_then_clamps_median_multiplier()
    {
        var baseline = new AdaptiveEarBaseline();

        for (var i = 0; i < 9; i++)
        {
            baseline.Observe(CreateFace(ear: 0.30), DefaultThresholds);
        }

        baseline.BaselineOpenEar.Should().BeNull();
        baseline.GetClosedThreshold(DefaultThresholds).Should().Be(DefaultThresholds.DefaultEarClosedThreshold);

        // Ignored samples: low confidence, wide head yaw, or out-of-range EAR
        baseline.Observe(CreateFace(ear: 0.32, confidence: 0.50f), DefaultThresholds);
        baseline.Observe(CreateFace(ear: 0.32, headYaw: 0.30), DefaultThresholds);
        baseline.Observe(CreateFace(ear: 0.12), DefaultThresholds);
        baseline.SampleCount.Should().Be(9);

        // 10th valid sample unlocks median baseline: 0.72 * 0.30 = 0.216
        baseline.Observe(CreateFace(ear: 0.30), DefaultThresholds);
        baseline.BaselineOpenEar.Should().BeApproximately(0.30, 1e-5);
        baseline.GetClosedThreshold(DefaultThresholds).Should().BeApproximately(0.216, 1e-4);

        // Caps at 30 samples and clamps within [MinEarThreshold, MaxEarThreshold]
        var highEarBaseline = new AdaptiveEarBaseline();
        for (var i = 0; i < 35; i++)
        {
            highEarBaseline.Observe(CreateFace(ear: 0.40), DefaultThresholds);
        }

        highEarBaseline.SampleCount.Should().Be(30);
        highEarBaseline.GetClosedThreshold(DefaultThresholds).Should().Be(DefaultThresholds.MaxEarThreshold);
    }

    [Fact]
    public void Normal_single_frame_blinks_do_not_trigger_sustained_eye_closure_or_drowsy()
    {
        var tracker = new FatigueWindowTracker();

        for (var step = 0; step < 30; step++)
        {
            var now = T0.AddMilliseconds(step * 500);
            // Physiological blink every 5 seconds (1 sample = 500ms < 2.0s)
            var isBlinkFrame = step % 10 == 5;
            var obs = CreateFace(ear: isBlinkFrame ? 0.12 : 0.29);

            var snapshot = tracker.Evaluate(obs, now, DefaultThresholds);
            var classification = AttentionClassifier.Classify(obs, luminance: 120, DefaultThresholds, snapshot);

            snapshot.IsSustainedEyeClosure.Should().BeFalse($"step {step} is at most a single blink");
            classification.State.Should().Be(RawAttentionState.Focused);
        }
    }

    [Fact]
    public void Sustained_eye_closure_for_two_seconds_triggers_drowsy_eyes_closed_sustained()
    {
        var tracker = new FatigueWindowTracker();

        // Warm open frame
        _ = tracker.Evaluate(CreateFace(0.29), T0, DefaultThresholds);

        // Eyes close at t=1.0s and stay closed through t=3.0s (2.0s duration >= DrowsyAfterSeconds)
        for (var step = 0; step <= 4; step++)
        {
            var now = T0.AddSeconds(1.0 + step * 0.5);
            var obs = CreateFace(ear: 0.13);
            var snapshot = tracker.Evaluate(obs, now, DefaultThresholds);
            var classification = AttentionClassifier.Classify(obs, luminance: 120, DefaultThresholds, snapshot);

            if (step < 4)
            {
                snapshot.IsSustainedEyeClosure.Should().BeFalse();
                classification.State.Should().Be(RawAttentionState.Focused);
            }
            else
            {
                snapshot.IsSustainedEyeClosure.Should().BeTrue();
                classification.State.Should().Be(RawAttentionState.Drowsy);
                classification.Reason.Should().Be(AttentionReasons.EyesClosedSustained);
            }
        }
    }

    [Fact]
    public void Perclos60_above_threshold_without_single_two_second_streak_triggers_perclos_high()
    {
        var window = new PerclosSlidingWindow();
        TemporalAttentionSnapshot? latest = null;

        // 40 samples over 40 seconds (1 Hz): alternate 1s closed, 1s open -> 50% closed (>= 0.35),
        // while each closed streak is only 0s (< 2.0s sustained threshold).
        for (var sec = 0; sec < 40; sec++)
        {
            var isClosed = sec % 2 == 0;
            var state = window.Observe(
                ear: isClosed ? 0.14 : 0.28,
                earClosedThreshold: 0.19,
                facePresent: true,
                now: T0.AddSeconds(sec),
                DefaultThresholds);

            latest = new TemporalAttentionSnapshot(
                EarClosedThreshold: 0.19,
                IsSustainedEyeClosure: state.IsSustainedEyeClosure,
                Perclos60: state.Perclos60);
        }

        latest.Should().NotBeNull();
        latest!.IsSustainedEyeClosure.Should().BeFalse();
        latest.Perclos60.Should().BeApproximately(0.50, 1e-4);

        var classification = AttentionClassifier.Classify(
            CreateFace(0.28),
            luminance: 120,
            DefaultThresholds,
            latest);

        classification.State.Should().Be(RawAttentionState.Drowsy);
        classification.Reason.Should().Be(AttentionReasons.PerclosHigh);
    }
}
