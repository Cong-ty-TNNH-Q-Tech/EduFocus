using EduFocus.Domain.Attention;
using EduFocus.Domain.Common;
using EduFocus.Domain.Privacy;
using EduFocus.Domain.ValueObjects;

namespace EduFocus.Domain.Entities;

/// <summary>
/// An attention state interval. Events open only when the state changes and are
/// closed exactly once; no frames or landmarks are stored (BR-13, ADR-23).
/// </summary>
public sealed class AttentionEvent
{
    public const int MaxAppNameLength = 128;
    public const int MaxNoteLength = 256;
    public const int MaxReasonCodeLength = 48;

    private AttentionEvent(
        AttentionEventId id,
        StudySessionId sessionId,
        AttentionState state,
        DateTime startedAtUtc,
        double? confidence,
        string? appName,
        DomainName? domain,
        string? note,
        DateTime createdAtUtc,
        string? reasonCode = null,
        double? meanEar = null,
        double? peakMar = null,
        double? gazeOffsetRatio = null)
    {
        Id = id;
        SessionId = sessionId;
        State = state;
        StartedAtUtc = startedAtUtc;
        Confidence = confidence;
        AppName = appName;
        Domain = domain;
        Note = note;
        CreatedAtUtc = createdAtUtc;
        ReasonCode = reasonCode;
        MeanEar = meanEar;
        PeakMar = peakMar;
        GazeOffsetRatio = gazeOffsetRatio;
    }

    public AttentionEventId Id { get; }

    public StudySessionId SessionId { get; }

    public AttentionState State { get; }

    public DateTime StartedAtUtc { get; }

    public DateTime? EndedAtUtc { get; private set; }

    public int DurationSeconds { get; private set; }

    public double? Confidence { get; }

    public string? AppName { get; }

    public DomainName? Domain { get; }

    public string? Note { get; }

    public string? ReasonCode { get; private set; }

    public double? MeanEar { get; private set; }

    public double? PeakMar { get; private set; }

    public double? GazeOffsetRatio { get; private set; }

    public DateTime CreatedAtUtc { get; }

    public bool IsOpen => EndedAtUtc is null;

    public static AttentionEvent Open(
        StudySessionId sessionId,
        AttentionState state,
        DateTime startedAtUtc,
        double? confidence = null,
        string? appName = null,
        DomainName? domain = null,
        string? note = null,
        DateTime? createdAtUtc = null,
        string? reasonCode = null,
        double? meanEar = null,
        double? peakMar = null,
        double? gazeOffsetRatio = null)
    {
        Guard.NotDefault(sessionId, nameof(sessionId));
        Guard.Defined(state, nameof(state));
        Guard.Utc(startedAtUtc, nameof(startedAtUtc));
        Guard.MaxLength(note, MaxNoteLength, nameof(note));
        Guard.MaxLength(reasonCode, MaxReasonCodeLength, nameof(reasonCode));

        if (confidence is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(confidence), confidence, "Confidence must be between 0 and 1.");
        if (meanEar.HasValue && (double.IsNaN(meanEar.Value) || meanEar.Value is < 0 or > 2))
            throw new ArgumentOutOfRangeException(nameof(meanEar), meanEar, "MeanEar must be between 0 and 2.");
        if (peakMar.HasValue && (double.IsNaN(peakMar.Value) || peakMar.Value is < 0 or > 5))
            throw new ArgumentOutOfRangeException(nameof(peakMar), peakMar, "PeakMar must be between 0 and 5.");
        if (gazeOffsetRatio.HasValue && (double.IsNaN(gazeOffsetRatio.Value) || gazeOffsetRatio.Value is < 0 or > 5))
            throw new ArgumentOutOfRangeException(nameof(gazeOffsetRatio), gazeOffsetRatio, "GazeOffsetRatio must be between 0 and 5.");

        var created = createdAtUtc ?? startedAtUtc;
        Guard.Utc(created, nameof(createdAtUtc));

        if (created < startedAtUtc)
            throw new ArgumentException("Creation time must not precede the event start.", nameof(createdAtUtc));

        return new AttentionEvent(
            AttentionEventId.New(),
            sessionId,
            state,
            startedAtUtc,
            confidence,
            TextSanitizer.Clean(appName, MaxAppNameLength),
            domain,
            TextSanitizer.Clean(note, MaxNoteLength),
            created,
            TextSanitizer.Clean(reasonCode, MaxReasonCodeLength),
            meanEar,
            peakMar,
            gazeOffsetRatio);
    }

    public void Close(DateTime endedAtUtc)
    {
        if (!IsOpen)
            throw new InvalidOperationException("Attention event is already closed.");

        Guard.Utc(endedAtUtc, nameof(endedAtUtc));

        if (endedAtUtc < StartedAtUtc)
            throw new ArgumentException("End time must not precede the event start.", nameof(endedAtUtc));

        DurationSeconds = (int)Math.Round(
            (endedAtUtc - StartedAtUtc).TotalSeconds,
            MidpointRounding.AwayFromZero);

        EndedAtUtc = endedAtUtc;
    }
}
