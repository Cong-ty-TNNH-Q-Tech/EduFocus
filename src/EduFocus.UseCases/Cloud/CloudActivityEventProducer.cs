using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EduFocus.Domain.Enums;
using EduFocus.Domain.ValueObjects;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.UseCases.Cloud;

/// <summary>
/// Publishes one activity_event the first time a session foregrounds a given
/// app or website. Names are sanitized and truncated; the deterministic client
/// event id makes replays idempotent on the relay.
/// </summary>
public sealed class CloudActivityEventProducer
{
    private readonly ICloudEventSink _sink;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly HashSet<string> _publishedKeys = new(StringComparer.Ordinal);
    private StudySessionId? _sessionId;

    public CloudActivityEventProducer(
        ICloudEventSink sink,
        IAppLogger logger,
        TimeProvider timeProvider)
    {
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    /// <summary>Resets the per-session dedupe set when a new session starts.</summary>
    public void SessionStarted(StudySessionId sessionId)
    {
        if (_sessionId == sessionId)
            return;

        _sessionId = sessionId;
        _publishedKeys.Clear();
    }

    public async Task<bool> TryPublishAsync(
        StudySessionId sessionId,
        string? appName,
        DomainName? domain,
        ActivityCategory category,
        DateTime observedAtUtc,
        CancellationToken cancellationToken = default)
    {
        try
        {
            SessionStarted(sessionId);

            var website = CloudActivityLimits.NormalizeName(domain?.Value);
            var kind = website is not null ? "website" : "app";
            var name = website ?? CloudActivityLimits.NormalizeName(appName);
            if (name is null)
                return false;

            // One alert per distinct name per session; the same site can be
            // reported once as a website and later merely as an app foreground.
            var key = name.ToLowerInvariant();
            if (!_publishedKeys.Add(key))
                return false;

            var localDate = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
            var payload = JsonSerializer.SerializeToElement(new
            {
                sessionId = sessionId.Value,
                localDate,
                kind,
                name,
                category = CloudActivityLimits.CategorySlug(category),
                observedAtUtc,
            });

            var queued = await _sink
                .TryEnqueueAsync(
                    CloudEventTypes.ActivityEvent,
                    payload,
                    ActivityClientEventId(sessionId, kind, name),
                    cancellationToken)
                .ConfigureAwait(false);

            if (!queued)
            {
                // The relay may simply be off; forget the key so the next
                // sample can retry once consent and the link are available.
                _publishedKeys.Remove(key);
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
                $"Could not queue an activity event ({ex.GetType().Name}).");
            return false;
        }
    }

    private static string ActivityClientEventId(
        StudySessionId sessionId,
        string kind,
        string name)
    {
        var hash = Convert.ToHexStringLower(
            SHA256.HashData(Encoding.UTF8.GetBytes($"{kind}:{name}")));
        return $"act:{sessionId.Value:N}:{kind[0]}:{hash[..12]}";
    }
}
