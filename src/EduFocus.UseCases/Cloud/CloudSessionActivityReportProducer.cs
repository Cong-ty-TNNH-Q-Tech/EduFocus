using System.Text.Json;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.ValueObjects;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.UseCases.Cloud;

/// <summary>
/// Builds the per-session app/website report once a session has ended. The
/// deterministic client event id and the outbox check make retries and startup
/// catch-up idempotent; the relay upserts by session id.
/// </summary>
public sealed class CloudSessionActivityReportProducer
{
    private static readonly TimeSpan CatchUpWindow = TimeSpan.FromHours(24);
    private const int CatchUpLimit = 50;
    private const int MaxSessionTrackedSeconds = 48 * 3_600;
    private const int MaxDailyYawnCount = 5_000;

    private readonly IStudySessionRepository _sessions;
    private readonly IActivitySampleRepository _samples;
    private readonly ICloudOutboxRepository _outbox;
    private readonly ICloudLinkRepository _links;
    private readonly ICloudEventSink _sink;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;

    public CloudSessionActivityReportProducer(
        IStudySessionRepository sessions,
        IActivitySampleRepository samples,
        ICloudOutboxRepository outbox,
        ICloudLinkRepository links,
        ICloudEventSink sink,
        IAppLogger logger,
        TimeProvider timeProvider)
    {
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _samples = samples ?? throw new ArgumentNullException(nameof(samples));
        _outbox = outbox ?? throw new ArgumentNullException(nameof(outbox));
        _links = links ?? throw new ArgumentNullException(nameof(links));
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<bool> TryPublishAsync(
        StudySessionId sessionId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var session = await _sessions
                .GetByIdAsync(sessionId, cancellationToken)
                .ConfigureAwait(false);
            if (session is null)
                return false;

            return await TryPublishCoreAsync(session, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Could not queue a session activity report ({ex.GetType().Name}).");
            return false;
        }
    }

    /// <summary>
    /// Retries reports for sessions that ended while the relay or the app was
    /// offline. Only the last 24 hours are considered.
    /// </summary>
    public async Task<int> TryPublishRecentAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var now = _timeProvider.GetUtcNow().UtcDateTime;
            var sessions = await _sessions
                .ListEndedSinceAsync(now - CatchUpWindow, CatchUpLimit, cancellationToken)
                .ConfigureAwait(false);

            var queued = 0;
            foreach (var session in sessions)
            {
                if (await TryPublishCoreAsync(session, cancellationToken).ConfigureAwait(false))
                    queued++;
            }

            return queued;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Could not catch up session activity reports ({ex.GetType().Name}).");
            return 0;
        }
    }

    private async Task<bool> TryPublishCoreAsync(
        StudySession session,
        CancellationToken cancellationToken)
    {
        if (session.Status == StudySessionStatus.Active || session.EndedAtUtc is null)
            return false;

        var link = await _links.GetAsync(cancellationToken).ConfigureAwait(false);
        if (link is not { IsLinked: true } || link.ActivitySharingConsentAtUtc is not { } consentAtUtc)
            return false;

        var shareFromUtc = link.LinkedAtUtc is { } linkedAtUtc && linkedAtUtc > consentAtUtc
            ? linkedAtUtc
            : consentAtUtc;
        if (session.StartedAtUtc < shareFromUtc)
            return false;

        var clientEventId = ClientEventId(session.Id);
        if (await _outbox.ExistsAsync(clientEventId, cancellationToken).ConfigureAwait(false))
            return false;

        var summary = await _samples
            .GetSessionActivitySummaryAsync(session.Id, CloudActivityLimits.MaxItemsPerKind, cancellationToken)
            .ConfigureAwait(false);

        var normalizedApps = NormalizeAndAggregateItems(summary.Apps, out var appsCapped);
        var normalizedWebsites = NormalizeAndAggregateItems(summary.Websites, out var websitesCapped);
        var rawTrackedSeconds = summary.TotalSeconds > 0
            ? summary.TotalSeconds
            : session.StudySeconds + session.DistractionSeconds + session.NeutralSeconds;
        var trackedSeconds = Math.Clamp(rawTrackedSeconds, 0, MaxSessionTrackedSeconds);

        var rawEndedAtUtc = session.EndedAtUtc.Value;
        if (rawEndedAtUtc <= session.StartedAtUtc
            && trackedSeconds <= 0
            && normalizedApps.Count == 0
            && normalizedWebsites.Count == 0
            && session.YawnCount <= 0
            && session.DrowsySeconds <= 0
            && session.GazeDistractedSeconds <= 0)
        {
            return false;
        }

        var effectiveEndedAtUtc = rawEndedAtUtc > session.StartedAtUtc
            ? rawEndedAtUtc
            : session.StartedAtUtc.AddSeconds(Math.Max(1, trackedSeconds));

        var apps = normalizedApps.ToList();
        var websites = normalizedWebsites.ToList();
        var appsTruncated = summary.AppsTruncated || appsCapped;
        var websitesTruncated = summary.WebsitesTruncated || websitesCapped;

        JsonElement payload;
        while (true)
        {
            payload = BuildPayload(
                session,
                effectiveEndedAtUtc,
                apps,
                websites,
                appsTruncated || apps.Count < normalizedApps.Count,
                websitesTruncated || websites.Count < normalizedWebsites.Count,
                trackedSeconds);

            if (payload.GetRawText().Length <= CloudActivityLimits.MaxPayloadLength)
                break;

            if (apps.Count == 0 && websites.Count == 0)
                break;

            apps = apps.Take(apps.Count / 2).ToList();
            websites = websites.Take(websites.Count / 2).ToList();
        }

        return await _sink
            .TryEnqueueAsync(CloudEventTypes.SessionActivityReport, payload, clientEventId, cancellationToken)
            .ConfigureAwait(false);
    }

    private static JsonElement BuildPayload(
        StudySession session,
        DateTime endedAtUtc,
        IReadOnlyList<NormalizedActivityItem> apps,
        IReadOnlyList<NormalizedActivityItem> websites,
        bool appsTruncated,
        bool websitesTruncated,
        int trackedSeconds)
    {
        return JsonSerializer.SerializeToElement(new
        {
            sessionId = session.Id.Value,
            localDate = session.StartLocalDate,
            startedAtUtc = session.StartedAtUtc,
            endedAtUtc,
            status = StatusSlug(session.Status),
            trigger = TriggerSlug(session.Trigger),
            trackedSeconds,
            apps = apps.Select(item => (object)new { name = item.Name, seconds = item.Seconds }).ToArray(),
            websites = websites.Select(item => (object)new { name = item.Name, seconds = item.Seconds }).ToArray(),
            appsTruncated,
            websitesTruncated,
            yawnCount = Math.Clamp(session.YawnCount, 0, MaxDailyYawnCount),
            drowsySeconds = Math.Clamp(session.DrowsySeconds, 0, MaxSessionTrackedSeconds),
            gazeDistractedSeconds = Math.Clamp(session.GazeDistractedSeconds, 0, MaxSessionTrackedSeconds),
        });
    }

    private static List<NormalizedActivityItem> NormalizeAndAggregateItems(
        IEnumerable<SessionActivityItem> items,
        out bool capped)
    {
        var merged = new Dictionary<string, (string DisplayName, long TotalSeconds)>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            var cleaned = CloudActivityLimits.NormalizeName(item.Name)?.Trim();
            if (string.IsNullOrWhiteSpace(cleaned))
            {
                continue;
            }

            var seconds = Math.Max(0, item.Seconds);
            if (merged.TryGetValue(cleaned, out var existing))
            {
                merged[cleaned] = (existing.DisplayName, existing.TotalSeconds + seconds);
            }
            else
            {
                merged[cleaned] = (cleaned, seconds);
            }
        }

        var ordered = merged.Values
            .OrderByDescending(entry => entry.TotalSeconds)
            .ThenBy(entry => entry.DisplayName, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new NormalizedActivityItem(
                entry.DisplayName,
                (int)Math.Clamp(entry.TotalSeconds, 0, MaxSessionTrackedSeconds)))
            .ToList();

        capped = ordered.Count > CloudActivityLimits.MaxItemsPerKind;
        return capped
            ? ordered.Take(CloudActivityLimits.MaxItemsPerKind).ToList()
            : ordered;
    }

    private static string ClientEventId(StudySessionId sessionId) =>
        $"session-report:{sessionId.Value:N}";

    private static string StatusSlug(StudySessionStatus status) => status switch
    {
        StudySessionStatus.Completed => "completed",
        StudySessionStatus.Aborted => "aborted",
        StudySessionStatus.Interrupted => "interrupted",
        _ => "unknown"
    };

    private static string TriggerSlug(SessionTrigger trigger) => trigger switch
    {
        SessionTrigger.Manual => "manual",
        SessionTrigger.Schedule => "schedule",
        SessionTrigger.Recovery => "recovery",
        _ => "unknown"
    };

    private sealed record NormalizedActivityItem(string Name, int Seconds);
}
