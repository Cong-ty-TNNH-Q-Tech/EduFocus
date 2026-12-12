namespace EduFocus.Domain.Attention;

public sealed class AttentionStateMachine
{
    private volatile AttentionThresholds _thresholds;
    private RawAttentionState _candidateState = RawAttentionState.Unknown;
    private DateTimeOffset _candidateSince;
    private bool _hasCandidate;

    public AttentionStateMachine(AttentionThresholds thresholds)
    {
        _thresholds = thresholds ?? throw new ArgumentNullException(nameof(thresholds));
    }

    public void UpdateThresholds(AttentionThresholds thresholds) =>
        _thresholds = thresholds ?? throw new ArgumentNullException(nameof(thresholds));

    public void ResetCandidate() => _hasCandidate = false;

    public AttentionState? CurrentState { get; private set; }
    public DateTimeOffset? CurrentStateSince { get; private set; }
    public string CurrentReason { get; private set; } = string.Empty;
    public RawAttentionState LastRawState { get; private set; } = RawAttentionState.Unknown;
    public string LastReason { get; private set; } = string.Empty;

    public AttentionState? Update(AttentionClassification classification, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(classification);

        LastRawState = classification.State;
        LastReason = classification.Reason;

        if (classification.State == RawAttentionState.CameraUnavailable)
        {
            Commit(AttentionState.CameraUnavailable, classification.Reason, now);
            _hasCandidate = false;
            return CurrentState;
        }

        var target = Map(classification.State);
        if (target is null)
        {
            _hasCandidate = false;
            return CurrentState;
        }

        if (target == CurrentState)
        {
            CurrentReason = classification.Reason;
            _hasCandidate = false;
            return CurrentState;
        }

        if (CurrentState == AttentionState.CameraUnavailable)
        {
            Commit(target.Value, classification.Reason, now);
            _hasCandidate = false;
            return CurrentState;
        }

        if (!_hasCandidate || _candidateState != classification.State)
        {
            _candidateState = classification.State;
            _candidateSince = now;
            _hasCandidate = true;
        }

        if ((now - _candidateSince).TotalSeconds >= RequiredSeconds(classification))
        {
            Commit(target.Value, classification.Reason, now);
            _hasCandidate = false;
        }

        return CurrentState;
    }

    private void Commit(AttentionState state, string reason, DateTimeOffset now)
    {
        if (state == CurrentState)
            return;

        CurrentState = state;
        CurrentStateSince = now;
        CurrentReason = reason;
    }

    private double RequiredSeconds(AttentionClassification classification)
    {
        // Temporal window reasons have already completed their multi-second/multi-minute window guard.
        if (classification.State == RawAttentionState.Drowsy
            && classification.Reason is AttentionReasons.EyesClosedSustained
                or AttentionReasons.PerclosHigh
                or AttentionReasons.FrequentYawning)
        {
            return 0;
        }

        return classification.State switch
        {
            RawAttentionState.Focused => _thresholds.FocusedAfterSeconds,
            RawAttentionState.Distracted => _thresholds.DistractedAfterSeconds,
            RawAttentionState.Absent => _thresholds.AbsentAfterSeconds,
            RawAttentionState.Drowsy => _thresholds.DrowsyAfterSeconds,
            RawAttentionState.LowLight => _thresholds.LowLightAfterSeconds,
            _ => 0,
        };
    }

    private static AttentionState? Map(RawAttentionState state) => state switch
    {
        RawAttentionState.Focused => AttentionState.Focused,
        RawAttentionState.Distracted => AttentionState.Distracted,
        RawAttentionState.Absent => AttentionState.Absent,
        RawAttentionState.Drowsy => AttentionState.Drowsy,
        RawAttentionState.LowLight => AttentionState.CameraUnavailable,
        RawAttentionState.CameraUnavailable => AttentionState.CameraUnavailable,
        _ => null,
    };
}
