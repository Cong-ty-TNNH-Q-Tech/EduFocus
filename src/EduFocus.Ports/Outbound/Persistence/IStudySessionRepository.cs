using EduFocus.Domain.Attention;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.Reports;
using EduFocus.Domain.ValueObjects;

namespace EduFocus.Ports.Outbound.Persistence;

/// <summary>
/// Study session persistence. The database guarantees at most one Active
/// session via the unique partial index UX_StudySessions_Active
/// (database_schema §8). Heartbeats and counter increments are targeted updates
/// so they cannot overwrite each other with a stale full-entity snapshot.
/// </summary>
public interface IStudySessionRepository
{
    Task<StudySession?> GetActiveAsync(CancellationToken cancellationToken = default);

    Task<StudySession?> GetByIdAsync(
        StudySessionId sessionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists sessions that ended after <paramref name="endedSinceUtc"/>, newest
    /// first. Startup catch-up uses this to report sessions whose end was
    /// missed while the desktop relay was offline.
    /// </summary>
    Task<IReadOnlyList<StudySession>> ListEndedSinceAsync(
        DateTime endedSinceUtc,
        int maxCount,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Aggregates every session whose local start date equals
    /// <paramref name="localDate"/> for the today dashboard (database schema
    /// §13.1). Returns null when no session exists for the day; raw activity
    /// samples are never read.
    /// </summary>
    Task<DailyStudySummary?> GetDailySummaryAsync(
        DateOnly localDate,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists every session whose stored local start date falls inside the
    /// inclusive range, ordered by start time (issue #36). Grouping stays on
    /// <see cref="StudySession.StartLocalDate"/>, so DST changes never move a
    /// session between report days and no raw samples are read.
    /// </summary>
    Task<IReadOnlyList<StudySession>> ListByLocalDateRangeAsync(
        DateOnly startLocalDate,
        DateOnly endLocalDate,
        CancellationToken cancellationToken = default);

    Task AddAsync(StudySession session, CancellationToken cancellationToken = default);

    Task UpdateAsync(StudySession session, CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies a heartbeat only while the session is Active and the stored
    /// heartbeat does not follow <paramref name="heartbeatAtUtc"/>. Returns false
    /// when no row matched, meaning the session already ended.
    /// </summary>
    Task<bool> RecordHeartbeatAsync(
        StudySessionId sessionId,
        DateTime heartbeatAtUtc,
        int activeSeconds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Increments the blocked-attempt counter without rewriting the heartbeat
    /// or other counters. Returns false when the session is no longer Active.
    /// </summary>
    Task<bool> IncrementBlockedAttemptCountAsync(
        StudySessionId sessionId,
        DateTime nowUtc,
        int count = 1,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds foreground-activity totals to an Active session with targeted
    /// increments: category seconds, the separate idle overlay, the online
    /// class overlay and the monitoring-eligible denominator. Eligibility is
    /// decided by the caller from the current monitoring policy, so idle time
    /// can still be expected monitoring time. Returns false when the session
    /// already ended. No other counters, including the heartbeat, are
    /// rewritten.
    /// </summary>
    Task<bool> AddActivitySecondsAsync(
        StudySessionId sessionId,
        ActivityCategory category,
        int categorySeconds,
        int idleSeconds,
        int onlineClassSeconds,
        int monitoringEligibleSeconds,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds attention seconds to an Active session with a targeted increment.
    /// <paramref name="confidence"/> updates the session's duration-weighted
    /// average and must be null for CameraUnavailable, which never enters the
    /// attention denominator. Returns false when the session already ended.
    /// </summary>
    Task<bool> AddAttentionSecondsAsync(
        StudySessionId sessionId,
        AttentionState state,
        int seconds,
        double? confidence,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates <see cref="StudySession.MonitoringEnabled"/> on an Active session
    /// with a targeted write so concurrent heartbeats and counters are preserved.
    /// </summary>
    Task<bool> SetMonitoringEnabledAsync(
        StudySessionId sessionId,
        bool monitoringEnabled,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    Task<bool> IncrementYawnCountAsync(
        StudySessionId sessionId,
        DateTime nowUtc,
        int count = 1,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(true);

    Task<bool> AddGazeDistractedSecondsAsync(
        StudySessionId sessionId,
        int seconds,
        DateTime nowUtc,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(true);

    async Task<bool> CompleteSessionAsync(
        StudySessionId sessionId,
        DateTime endedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var session = await GetByIdAsync(sessionId, cancellationToken).ConfigureAwait(false);
        if (session is null || !session.IsActive)
            return false;

        var effectiveEnd = endedAtUtc < session.LastHeartbeatAtUtc ? session.LastHeartbeatAtUtc : endedAtUtc;
        if (effectiveEnd < session.UpdatedAtUtc)
            effectiveEnd = session.UpdatedAtUtc;
        session.Complete(effectiveEnd);
        await UpdateAsync(session, cancellationToken).ConfigureAwait(false);
        return true;
    }

    Task<bool> InterruptSessionAsync(
        StudySessionId sessionId,
        CancellationToken cancellationToken = default) =>
        InterruptSessionAsync(sessionId, note: null, nowUtc: null, cancellationToken);

    async Task<bool> InterruptSessionAsync(
        StudySessionId sessionId,
        string? note,
        DateTime? nowUtc = null,
        CancellationToken cancellationToken = default)
    {
        var session = await GetByIdAsync(sessionId, cancellationToken).ConfigureAwait(false);
        if (session is null || !session.IsActive)
            return false;

        if (note is not null)
        {
            var stamp = nowUtc ?? session.UpdatedAtUtc;
            if (stamp < session.UpdatedAtUtc)
                stamp = session.UpdatedAtUtc;
            session.SetNote(note, stamp);
        }

        session.Interrupt();
        await UpdateAsync(session, cancellationToken).ConfigureAwait(false);
        return true;
    }

    async Task<bool> AbortSessionAsync(
        StudySessionId sessionId,
        DateTime abortedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var session = await GetByIdAsync(sessionId, cancellationToken).ConfigureAwait(false);
        if (session is null || !session.IsActive)
            return false;

        var effectiveEnd = abortedAtUtc < session.LastHeartbeatAtUtc ? session.LastHeartbeatAtUtc : abortedAtUtc;
        if (effectiveEnd < session.UpdatedAtUtc)
            effectiveEnd = session.UpdatedAtUtc;
        session.Abort(effectiveEnd);
        await UpdateAsync(session, cancellationToken).ConfigureAwait(false);
        return true;
    }
}
