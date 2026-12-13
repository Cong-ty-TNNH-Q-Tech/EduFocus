namespace EduFocus.Domain.Attention;

/// <summary>
/// Coordinates adaptive EAR baseline calibration, 60-second PERCLOS tracking, yawn bout detection,
/// and the 5m/10m sliding fatigue window for a study session (ADR-23 §3.1 - §3.3).
/// </summary>
public sealed class FatigueWindowTracker
{
    private static readonly TimeSpan TenMinuteWindow = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan FiveMinuteWindow = TimeSpan.FromMinutes(5);

    private readonly object _gate = new();
    private readonly AdaptiveEarBaseline _earBaseline = new();
    private readonly PerclosSlidingWindow _perclosWindow = new();
    private readonly YawnBoutDetector _yawnDetector = new();
    private readonly Queue<YawnCompletedEvent> _recentYawns = new();

    public int TotalSessionYawns { get; private set; }

    public double? BaselineOpenEar => _earBaseline.BaselineOpenEar;

    public TemporalAttentionSnapshot Evaluate(
        FaceObservation observation,
        DateTimeOffset now,
        AttentionThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(thresholds);

        lock (_gate)
        {
            var earThreshold = _earBaseline.Observe(observation, thresholds);
            var perclos = _perclosWindow.Observe(
                observation.EyeAspectRatio,
                earThreshold,
                observation.FacePresent,
                now,
                thresholds);

            var completedYawn = _yawnDetector.Observe(observation, now, thresholds);
            if (completedYawn is not null)
            {
                _recentYawns.Enqueue(completedYawn);
                TotalSessionYawns++;
            }

            PruneYawnsLocked(now);

            var yawnCount10m = _recentYawns.Count;
            var fiveMinCutoff = now - FiveMinuteWindow;
            var yawnCount5m = 0;
            foreach (var y in _recentYawns)
            {
                if (y.EndedAtUtc >= fiveMinCutoff)
                    yawnCount5m++;
            }

            var isHighFatigue = thresholds.EnableYawnDetection && (
                yawnCount10m >= thresholds.FrequentYawnCountPer10Min
                || (yawnCount5m >= 1 && perclos.Perclos60 is { } p60 && p60 >= thresholds.CombinedYawnPerclosRatio));

            var fatigue = isHighFatigue
                ? FatigueIndicator.HighFatigue
                : (thresholds.EnableYawnDetection && yawnCount10m >= 1
                    ? FatigueIndicator.MildYawning
                    : FatigueIndicator.None);

            return new TemporalAttentionSnapshot(
                EarClosedThreshold: earThreshold,
                IsSustainedEyeClosure: perclos.IsSustainedEyeClosure,
                Perclos60: perclos.Perclos60,
                YawnCount5m: yawnCount5m,
                YawnCount10m: yawnCount10m,
                Fatigue: fatigue,
                CompletedYawn: completedYawn);
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _earBaseline.Reset();
            _perclosWindow.Reset();
            _yawnDetector.Reset();
            _recentYawns.Clear();
            TotalSessionYawns = 0;
        }
    }

    public void ClearYawnHistory()
    {
        lock (_gate)
        {
            _yawnDetector.Reset();
            _recentYawns.Clear();
        }
    }

    private void PruneYawnsLocked(DateTimeOffset now)
    {
        var cutoff = now - TenMinuteWindow;
        while (_recentYawns.Count > 0 && _recentYawns.Peek().EndedAtUtc < cutoff)
        {
            _recentYawns.Dequeue();
        }
    }
}
