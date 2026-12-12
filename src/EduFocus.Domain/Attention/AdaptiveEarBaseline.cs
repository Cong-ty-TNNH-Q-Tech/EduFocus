namespace EduFocus.Domain.Attention;

/// <summary>
/// Estimates a student's individual open-eye EAR baseline over the first 30 valid
/// frontal samples of a study session using a median filter (ADR-23 §3.1).
/// </summary>
public sealed class AdaptiveEarBaseline
{
    public const int MinCalibrationSamples = 10;
    public const int MaxCalibrationSamples = 30;
    private const float MinConfidence = 0.75f;
    private const double MaxFrontalYaw = 0.18;
    private const double MinPlausibleOpenEar = 0.18;
    private const double MaxPlausibleOpenEar = 0.45;

    private readonly object _gate = new();
    private readonly List<double> _samples = new(MaxCalibrationSamples);
    private double? _cachedMedian;

    public int SampleCount
    {
        get
        {
            lock (_gate)
            {
                return _samples.Count;
            }
        }
    }

    public double? BaselineOpenEar
    {
        get
        {
            lock (_gate)
            {
                return _samples.Count >= MinCalibrationSamples ? _cachedMedian : null;
            }
        }
    }

    public double Observe(FaceObservation observation, AttentionThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(thresholds);

        lock (_gate)
        {
            if (_samples.Count < MaxCalibrationSamples
                && observation.FacePresent
                && observation.Confidence >= MinConfidence
                && Math.Abs(observation.SignedHeadYawRatio ?? observation.HeadYawRatio) <= MaxFrontalYaw
                && observation.EyeAspectRatio is > MinPlausibleOpenEar and < MaxPlausibleOpenEar)
            {
                _samples.Add(observation.EyeAspectRatio.Value);
                if (_samples.Count >= MinCalibrationSamples)
                {
                    _cachedMedian = GazeAndFatigueMetrics.ComputeMedian(_samples);
                }
            }

            return GetClosedThresholdLocked(thresholds);
        }
    }

    public double GetClosedThreshold(AttentionThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);

        lock (_gate)
        {
            return GetClosedThresholdLocked(thresholds);
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _samples.Clear();
            _cachedMedian = null;
        }
    }

    private double GetClosedThresholdLocked(AttentionThresholds thresholds)
    {
        if (_samples.Count < MinCalibrationSamples || _cachedMedian is null)
            return thresholds.DefaultEarClosedThreshold;

        return Math.Clamp(
            thresholds.AdaptiveEarMultiplier * _cachedMedian.Value,
            thresholds.MinEarThreshold,
            thresholds.MaxEarThreshold);
    }
}
