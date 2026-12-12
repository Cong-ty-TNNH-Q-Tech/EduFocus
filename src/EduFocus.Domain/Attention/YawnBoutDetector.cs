namespace EduFocus.Domain.Attention;

/// <summary>
/// Temporal yawn bout detector over Mouth Aspect Ratio (MAR) that separates genuine yawns
/// (sustained opening 2.5s..9.0s followed by 8.0s refractory cooldown) from rapid online-class speech (ADR-23 §3.3).
/// </summary>
public sealed class YawnBoutDetector
{
    private const float MinMouthConfidence = 0.65f;
    private const int MaxToleratedSubThresholdDrops = 1;

    private readonly object _gate = new();
    private DateTimeOffset? _boutStartUtc;
    private DateTimeOffset? _lastAboveThresholdUtc;
    private double _peakMar;
    private int _consecutiveDrops;
    private bool _boutAbortedTooLong;
    private bool _awaitingMouthCloseForCooldown;
    private DateTimeOffset? _cooldownUntilUtc;

    public YawnCompletedEvent? Observe(
        FaceObservation observation,
        DateTimeOffset now,
        AttentionThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(observation);
        ArgumentNullException.ThrowIfNull(thresholds);

        if (!thresholds.EnableYawnDetection)
            return null;

        lock (_gate)
        {
            var hasReliableMouth = observation.FacePresent
                && observation.MouthAspectRatio is { } rawMar
                && !double.IsNaN(rawMar)
                && (observation.MouthConfidence is null || observation.MouthConfidence.Value >= MinMouthConfidence);

            if (!hasReliableMouth)
            {
                return HandleDropOrInvalidSampleLocked(mar: null, now, thresholds);
            }

            var mar = observation.MouthAspectRatio!.Value;

            if (_awaitingMouthCloseForCooldown)
            {
                if (mar < thresholds.YawnResetMarThreshold)
                {
                    _awaitingMouthCloseForCooldown = false;
                    _cooldownUntilUtc = now.AddSeconds(thresholds.YawnCooldownSeconds);
                }

                return null;
            }

            if (_cooldownUntilUtc is { } cooldownEnd && now < cooldownEnd)
            {
                return null;
            }

            if (_boutAbortedTooLong)
            {
                if (mar < thresholds.YawnResetMarThreshold)
                    _boutAbortedTooLong = false;
                return null;
            }

            if (mar >= thresholds.YawnMarThreshold)
            {
                _boutStartUtc ??= now;
                _lastAboveThresholdUtc = now;
                _peakMar = Math.Max(_peakMar, mar);
                _consecutiveDrops = 0;

                var activeDuration = (now - _boutStartUtc.Value).TotalSeconds;
                if (activeDuration > thresholds.YawnMaxDurationSeconds)
                {
                    ClearActiveBoutLocked();
                    _boutAbortedTooLong = true;
                }

                return null;
            }

            return HandleDropOrInvalidSampleLocked(mar, now, thresholds);
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            ClearActiveBoutLocked();
            _boutAbortedTooLong = false;
            _awaitingMouthCloseForCooldown = false;
            _cooldownUntilUtc = null;
        }
    }

    private YawnCompletedEvent? HandleDropOrInvalidSampleLocked(
        double? mar,
        DateTimeOffset now,
        AttentionThresholds thresholds)
    {
        if (_boutStartUtc is null || _lastAboveThresholdUtc is null)
            return null;

        // Allow at most 1 brief sub-threshold frame when mouth is still partially open (>= reset threshold).
        // Speech drops below YawnResetMarThreshold (0.30) immediately on syllable closure, ending the short bout.
        if (mar.HasValue && mar.Value >= thresholds.YawnResetMarThreshold && _consecutiveDrops < MaxToleratedSubThresholdDrops)
        {
            _consecutiveDrops++;
            return null;
        }

        var started = _boutStartUtc.Value;
        var ended = _lastAboveThresholdUtc.Value;
        var peak = _peakMar;
        var duration = (ended - started).TotalSeconds;
        ClearActiveBoutLocked();

        if (duration >= thresholds.YawnMinDurationSeconds && duration <= thresholds.YawnMaxDurationSeconds)
        {
            if (mar.HasValue && mar.Value < thresholds.YawnResetMarThreshold)
            {
                _cooldownUntilUtc = now.AddSeconds(thresholds.YawnCooldownSeconds);
                _awaitingMouthCloseForCooldown = false;
            }
            else
            {
                _awaitingMouthCloseForCooldown = true;
            }

            return new YawnCompletedEvent(started, ended, duration, peak);
        }

        return null;
    }

    private void ClearActiveBoutLocked()
    {
        _boutStartUtc = null;
        _lastAboveThresholdUtc = null;
        _peakMar = 0;
        _consecutiveDrops = 0;
    }
}
