namespace EduFocus.Domain.Attention;

public static class AttentionReasons
{
    public const string CameraUnavailable = "camera-unavailable";
    public const string NoFaceLowLight = "no-face-low-light";
    public const string NoFace = "no-face";
    public const string EyesClosed = "eyes-closed";
    public const string EyesClosedSustained = "eyes-closed-sustained";
    public const string PerclosHigh = "perclos-high";
    public const string FrequentYawning = "frequent-yawning";
    public const string GazeOffScreenHorizontal = "gaze-off-screen-horizontal";
    public const string GazeDownOffScreen = "gaze-down-off-screen";
    public const string GazeCompensatedFrontal = "gaze-compensated-frontal";
    public const string Frontal = "frontal";
    public const string OffScreen = "off-screen";
}

public enum FatigueIndicator
{
    None = 0,
    MildYawning = 1,
    HighFatigue = 2,
}

public sealed record YawnCompletedEvent(
    DateTimeOffset StartedAtUtc,
    DateTimeOffset EndedAtUtc,
    double DurationSeconds,
    double PeakMar);

public readonly record struct IrisGazeEstimate(
    double HorizontalRatio,
    double VerticalRatio,
    bool Reliable);

public sealed record GazeCalibrationResult(
    bool Succeeded,
    double OffsetX,
    double OffsetY,
    int ValidSampleCount,
    string? FailureReason = null);

public sealed record TemporalAttentionSnapshot(
    double? EarClosedThreshold = null,
    bool IsSustainedEyeClosure = false,
    double? Perclos60 = null,
    int YawnCount5m = 0,
    int YawnCount10m = 0,
    FatigueIndicator Fatigue = FatigueIndicator.None,
    YawnCompletedEvent? CompletedYawn = null);

/// <summary>
/// Pure scalar feature formulas for 478-point MediaPipe Face Mesh + Iris landmarks (ADR-23).
/// Operates exclusively on transient in-memory coordinate spans without retaining frames or vectors.
/// </summary>
public static class GazeAndFatigueMetrics
{
    private const double Epsilon = 1e-6;
    private const double GazeReliabilityEarMargin = 0.02;
    private const double MaxCalibrationOffset = 0.35;
    private const int MinCalibrationValidSamples = 3;

    // MediaPipe Face Mesh 478-landmark indices (ADR-23 §3.1 - §3.3)
    public static ReadOnlySpan<int> LeftEyeIndices => [33, 160, 158, 133, 153, 144];
    public static ReadOnlySpan<int> RightEyeIndices => [362, 385, 387, 263, 373, 380];
    public const int LeftIrisCenterIndex = 468;
    public const int RightIrisCenterIndex = 473;
    public static ReadOnlySpan<int> InnerMouthIndices => [78, 81, 13, 311, 308, 402, 14, 178];

    public static double ComputeEyeAspectRatio(ReadOnlySpan<Landmark> eye6)
    {
        if (eye6.Length != 6)
            throw new ArgumentException("Eye aspect ratio requires exactly 6 contour landmarks.", nameof(eye6));

        var vertical1 = Distance(eye6[1], eye6[5]);
        var vertical2 = Distance(eye6[2], eye6[4]);
        var horizontal = Distance(eye6[0], eye6[3]);
        return (vertical1 + vertical2) / (2.0 * horizontal + Epsilon);
    }

    public static double ComputeMeanEyeAspectRatio(ReadOnlySpan<Landmark> leftEye6, ReadOnlySpan<Landmark> rightEye6) =>
        (ComputeEyeAspectRatio(leftEye6) + ComputeEyeAspectRatio(rightEye6)) * 0.5;

    public static double ComputeMouthAspectRatio(ReadOnlySpan<Landmark> mouth8)
    {
        if (mouth8.Length != 8)
            throw new ArgumentException("Mouth aspect ratio requires exactly 8 inner-lip landmarks.", nameof(mouth8));

        var v1 = Distance(mouth8[1], mouth8[7]);
        var v2 = Distance(mouth8[2], mouth8[6]);
        var v3 = Distance(mouth8[3], mouth8[5]);
        var width = Distance(mouth8[0], mouth8[4]);
        return (v1 + v2 + v3) / (3.0 * width + Epsilon);
    }

    public static IrisGazeEstimate ComputeIrisGaze(
        ReadOnlySpan<Landmark> leftEye6,
        Landmark leftIrisCenter,
        ReadOnlySpan<Landmark> rightEye6,
        Landmark rightIrisCenter,
        double currentEar,
        double earClosedThreshold)
    {
        if (leftEye6.Length != 6 || rightEye6.Length != 6)
            return new IrisGazeEstimate(0, 0, Reliable: false);

        if (currentEar < earClosedThreshold + GazeReliabilityEarMargin)
            return new IrisGazeEstimate(0, 0, Reliable: false);

        var (lx, ly, lOk) = ComputeSingleEyeGaze(leftEye6, leftIrisCenter);
        var (rx, ry, rOk) = ComputeSingleEyeGaze(rightEye6, rightIrisCenter);

        if (!lOk || !rOk)
            return new IrisGazeEstimate(0, 0, Reliable: false);

        var gx = Math.Clamp((lx + rx) * 0.5, -0.5, 0.5);
        var gy = Math.Clamp((ly + ry) * 0.5, -0.5, 0.5);
        return new IrisGazeEstimate(gx, gy, Reliable: true);
    }

    public static GazeCalibrationResult ComputeCalibrationOffset(
        IEnumerable<(double GazeX, double GazeY, bool Reliable)> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);

        var xs = new List<double>();
        var ys = new List<double>();
        foreach (var (gx, gy, reliable) in samples)
        {
            if (!reliable || double.IsNaN(gx) || double.IsNaN(gy) || double.IsInfinity(gx) || double.IsInfinity(gy))
                continue;

            xs.Add(gx);
            ys.Add(gy);
        }

        if (xs.Count < MinCalibrationValidSamples)
        {
            return new GazeCalibrationResult(
                Succeeded: false,
                OffsetX: 0,
                OffsetY: 0,
                ValidSampleCount: xs.Count,
                FailureReason: "Không thu đủ mẫu ánh mắt rõ nét. Hãy mở mắt bình thường và nhìn thẳng vào điểm tâm.");
        }

        var medianX = Math.Clamp(ComputeMedian(xs), -MaxCalibrationOffset, MaxCalibrationOffset);
        var medianY = Math.Clamp(ComputeMedian(ys), -MaxCalibrationOffset, MaxCalibrationOffset);
        return new GazeCalibrationResult(
            Succeeded: true,
            OffsetX: medianX,
            OffsetY: medianY,
            ValidSampleCount: xs.Count);
    }

    internal static double ComputeMedian(List<double> values)
    {
        var copy = values.ToArray();
        Array.Sort(copy);
        var mid = copy.Length / 2;
        return copy.Length % 2 == 1
            ? copy[mid]
            : (copy[mid - 1] + copy[mid]) * 0.5;
    }

    private static (double Gx, double Gy, bool Valid) ComputeSingleEyeGaze(
        ReadOnlySpan<Landmark> eye6,
        Landmark iris)
    {
        // Order corners left-to-right in image coordinates so +Gx always points toward +X
        // for both eyes, matching SignedHeadYawRatio = (nose.X - eyeMidX) / interocular.
        var leftCorner = eye6[0].X <= eye6[3].X ? eye6[0] : eye6[3];
        var rightCorner = eye6[0].X <= eye6[3].X ? eye6[3] : eye6[0];

        var dx = (double)rightCorner.X - leftCorner.X;
        var dy = (double)rightCorner.Y - leftCorner.Y;
        var spanSq = dx * dx + dy * dy;
        if (spanSq < 1.0)
            return (0, 0, false);

        var proj = (((iris.X - leftCorner.X) * dx) + ((iris.Y - leftCorner.Y) * dy)) / (spanSq + Epsilon) - 0.5;

        var upperLidY = (eye6[1].Y + eye6[2].Y) * 0.5;
        var lowerLidY = (eye6[4].Y + eye6[5].Y) * 0.5;
        var lidSpan = Math.Abs(lowerLidY - upperLidY);
        if (lidSpan < 0.5)
            return (0, 0, false);

        var vert = ((iris.Y - upperLidY) / (lidSpan + Epsilon)) - 0.5;
        return (Math.Clamp(proj, -0.5, 0.5), Math.Clamp(vert, -0.5, 0.5), true);
    }

    private static double Distance(Landmark a, Landmark b)
    {
        var dx = (double)a.X - b.X;
        var dy = (double)a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
