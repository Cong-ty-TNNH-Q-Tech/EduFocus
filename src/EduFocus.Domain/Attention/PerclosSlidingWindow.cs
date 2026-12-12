namespace EduFocus.Domain.Attention;

public readonly record struct PerclosEvaluation(
    bool IsEyeClosedFrame,
    bool IsSustainedEyeClosure,
    double? Perclos60,
    int ValidSampleCount,
    int ClosedSampleCount);

/// <summary>
/// Sliding 60-second PERCLOS window and continuous eye-closure streak detector (ADR-23 §3.1).
/// Filters out 100-350ms physiological blinks while catching >= 2.0s microsleeps and high PERCLOS.
/// </summary>
public sealed class PerclosSlidingWindow
{
    private readonly object _gate = new();
    private readonly Queue<(DateTimeOffset Timestamp, bool IsClosed)> _window = new();
    private int _closedCount;
    private DateTimeOffset? _closedSinceUtc;

    public PerclosEvaluation Observe(
        double? ear,
        double earClosedThreshold,
        bool facePresent,
        DateTimeOffset now,
        AttentionThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);

        lock (_gate)
        {
            PruneExpiredLocked(now, thresholds.PerclosWindowSeconds);

            if (!facePresent || ear is null || double.IsNaN(ear.Value))
            {
                _closedSinceUtc = null;
                return BuildEvaluationLocked(isClosedFrame: false, isSustained: false, thresholds);
            }

            var isClosed = ear.Value < earClosedThreshold;
            _window.Enqueue((now, isClosed));
            if (isClosed)
                _closedCount++;

            var isSustained = false;
            if (isClosed)
            {
                _closedSinceUtc ??= now;
                isSustained = (now - _closedSinceUtc.Value).TotalSeconds >= thresholds.DrowsyAfterSeconds;
            }
            else
            {
                _closedSinceUtc = null;
            }

            return BuildEvaluationLocked(isClosed, isSustained, thresholds);
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            _window.Clear();
            _closedCount = 0;
            _closedSinceUtc = null;
        }
    }

    private void PruneExpiredLocked(DateTimeOffset now, double windowSeconds)
    {
        var cutoff = now - TimeSpan.FromSeconds(Math.Max(1.0, windowSeconds));
        while (_window.Count > 0 && _window.Peek().Timestamp < cutoff)
        {
            var removed = _window.Dequeue();
            if (removed.IsClosed)
                _closedCount = Math.Max(0, _closedCount - 1);
        }
    }

    private PerclosEvaluation BuildEvaluationLocked(
        bool isClosedFrame,
        bool isSustained,
        AttentionThresholds thresholds)
    {
        var valid = _window.Count;
        double? perclos = valid >= Math.Max(1, thresholds.PerclosMinSamples)
            ? (double)_closedCount / valid
            : null;

        return new PerclosEvaluation(
            IsEyeClosedFrame: isClosedFrame,
            IsSustainedEyeClosure: isSustained,
            Perclos60: perclos,
            ValidSampleCount: valid,
            ClosedSampleCount: _closedCount);
    }
}
