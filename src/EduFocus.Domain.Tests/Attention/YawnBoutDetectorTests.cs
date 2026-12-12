using EduFocus.Domain.Attention;
using FluentAssertions;
using Xunit;

namespace EduFocus.Domain.Tests.Attention;

public sealed class YawnBoutDetectorTests
{
    private static readonly AttentionThresholds DefaultThresholds = new();
    private static readonly DateTimeOffset T0 = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    private static FaceObservation CreateMouthObservation(double mar, double ear = 0.28, float mouthConfidence = 0.90f) => new(
        CameraAvailable: true,
        FacePresent: true,
        FaceCount: 1,
        Confidence: 0.93f,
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
        HeadYawRatio: 0.05,
        HeadPitchRatio: 0.04,
        LandmarksAvailable: true,
        EyeAspectRatio: ear,
        MouthAspectRatio: mar,
        MouthConfidence: mouthConfidence);

    [Fact]
    public void ComputeMouthAspectRatio_calculates_inner_lip_opening_ratio()
    {
        // Width m1..m5 = 30; 3 vertical pairs each open by 21 -> MAR = (21 + 21 + 21) / (3 * 30) = 0.70
        Span<Landmark> yawnMouth =
        [
            new Landmark(100, 200), // m1 (78)
            new Landmark(108, 189.5f), // m2 (81)
            new Landmark(115, 189.5f), // m3 (13)
            new Landmark(122, 189.5f), // m4 (311)
            new Landmark(130, 200), // m5 (308)
            new Landmark(122, 210.5f), // m6 (402)
            new Landmark(115, 210.5f), // m7 (14)
            new Landmark(108, 210.5f), // m8 (178)
        ];

        GazeAndFatigueMetrics.ComputeMouthAspectRatio(yawnMouth).Should().BeApproximately(0.70, 1e-4);
    }

    [Fact]
    public void Rapid_talking_oscillations_during_online_class_produce_zero_yawns()
    {
        var detector = new YawnBoutDetector();
        var yawns = new List<YawnCompletedEvent>();
        double[] speechSequence = [0.58, 0.20, 0.65, 0.18, 0.72, 0.22, 0.61, 0.15, 0.68, 0.19, 0.64, 0.14];

        for (var i = 0; i < 48; i++)
        {
            var mar = speechSequence[i % speechSequence.Length];
            var evt = detector.Observe(CreateMouthObservation(mar), T0.AddSeconds(i * 0.5), DefaultThresholds);
            if (evt is not null)
                yawns.Add(evt);
        }

        yawns.Should().BeEmpty("continuous speech closes the mouth every 0.5-1.0s and must never count as yawning");
    }

    [Fact]
    public void Sustained_yawn_between_2_5_and_9_seconds_emits_single_event_and_enforces_8_second_cooldown()
    {
        var detector = new YawnBoutDetector();
        var events = new List<YawnCompletedEvent>();

        // Yawn 1: open for 3.5 seconds (t=0.0s .. t=3.5s) with 1 minor jitter frame (0.56) at t=1.5s, closes at t=4.0s
        (double TimeSec, double Mar)[] timeline =
        [
            (0.0, 0.64),
            (0.5, 0.72),
            (1.0, 0.78),
            (1.5, 0.56), // 1 brief sub-threshold sample tolerated
            (2.0, 0.75),
            (2.5, 0.70),
            (3.0, 0.66),
            (3.5, 0.62),
            (4.0, 0.20), // closes -> emits yawn 1 (duration 3.5s, peak 0.78) and starts 8s cooldown until t=12.0s
            // Immediate second opening inside 8s cooldown (t=5.0..8.5s) must be suppressed
            (5.0, 0.70),
            (6.0, 0.74),
            (7.0, 0.72),
            (8.0, 0.70),
            (8.5, 0.18),
            // After t=12.0s cooldown expires, a second genuine yawn (t=13.0..16.0s, closes at 16.5s) is counted
            (13.0, 0.65),
            (14.0, 0.80),
            (15.0, 0.76),
            (16.0, 0.63),
            (16.5, 0.19),
        ];

        foreach (var (sec, mar) in timeline)
        {
            var evt = detector.Observe(CreateMouthObservation(mar), T0.AddSeconds(sec), DefaultThresholds);
            if (evt is not null)
                events.Add(evt);
        }

        events.Should().HaveCount(2);
        events[0].DurationSeconds.Should().BeApproximately(3.5, 1e-4);
        events[0].PeakMar.Should().BeApproximately(0.78, 1e-4);
        events[1].DurationSeconds.Should().BeApproximately(3.0, 1e-4);
        events[1].PeakMar.Should().BeApproximately(0.80, 1e-4);
    }

    [Fact]
    public void Three_yawns_within_ten_minutes_upgrade_classification_to_drowsy_frequent_yawning()
    {
        var tracker = new FatigueWindowTracker();

        void SimulateYawnAt(double startMinute)
        {
            var baseTime = T0.AddMinutes(startMinute);
            for (var step = 0; step <= 6; step++)
            {
                _ = tracker.Evaluate(CreateMouthObservation(0.72), baseTime.AddSeconds(step * 0.5), DefaultThresholds);
            }

            _ = tracker.Evaluate(CreateMouthObservation(0.18), baseTime.AddSeconds(3.5), DefaultThresholds);
        }

        SimulateYawnAt(0);
        var afterOne = tracker.Evaluate(CreateMouthObservation(0.15), T0.AddMinutes(1), DefaultThresholds);
        afterOne.YawnCount10m.Should().Be(1);
        afterOne.Fatigue.Should().Be(FatigueIndicator.MildYawning);
        AttentionClassifier.Classify(CreateMouthObservation(0.15), 120, DefaultThresholds, afterOne)
            .State.Should().Be(RawAttentionState.Focused);

        SimulateYawnAt(3);
        SimulateYawnAt(7);

        var afterThree = tracker.Evaluate(CreateMouthObservation(0.15), T0.AddMinutes(8), DefaultThresholds);
        afterThree.YawnCount10m.Should().Be(3);
        afterThree.Fatigue.Should().Be(FatigueIndicator.HighFatigue);

        var classification = AttentionClassifier.Classify(CreateMouthObservation(0.15), 120, DefaultThresholds, afterThree);
        classification.State.Should().Be(RawAttentionState.Drowsy);
        classification.Reason.Should().Be(AttentionReasons.FrequentYawning);

        // Once 10-minute sliding window rolls past the first yawn (at t=11 min, only 2 yawns remain in [1..11m])
        var afterWindowSlide = tracker.Evaluate(CreateMouthObservation(0.15), T0.AddMinutes(11), DefaultThresholds);
        afterWindowSlide.YawnCount10m.Should().Be(2);
        afterWindowSlide.Fatigue.Should().Be(FatigueIndicator.MildYawning);
    }
}
