using System.Text.Json;
using EduFocus.Domain.Enums;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.UseCases.Cloud;

/// <summary>
/// Publishes aggregate <c>protection_state</c> events (#148) whenever protection
/// changes, on startup, and periodically so the parent mobile app sees the latest
/// ON/OFF state, ownership source and temporary schedule override.
/// </summary>
public sealed class CloudProtectionStateProducer
{
    private readonly IAppSettingsRepository _settings;
    private readonly ICloudEventSink _sink;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;

    public CloudProtectionStateProducer(
        IAppSettingsRepository settings,
        ICloudEventSink sink,
        IAppLogger logger,
        TimeProvider timeProvider)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<bool> TryPublishAsync(
        string? overrideSource = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var settings = await _settings.GetAsync(cancellationToken).ConfigureAwait(false);
            if (settings is null)
                return false;

            var now = _timeProvider.GetUtcNow();
            var localNow = TimeZoneInfo.ConvertTime(now, _timeProvider.LocalTimeZone);
            var localDate = DateOnly.FromDateTime(localNow.DateTime).ToString("yyyy-MM-dd");

            var source = !string.IsNullOrWhiteSpace(overrideSource)
                ? overrideSource
                : MapSource(settings.ProtectionEnabled, settings.ProtectionSource);

            var changedAt = new DateTimeOffset(
                DateTime.SpecifyKind(settings.UpdatedAtUtc, DateTimeKind.Utc));
            if (changedAt > now)
                changedAt = now;

            DateTimeOffset? scheduleOverrideUntil = settings.ScheduleOverrideUntilUtc is { } until
                ? new DateTimeOffset(DateTime.SpecifyKind(until, DateTimeKind.Utc))
                : null;

            var payload = scheduleOverrideUntil is { } overrideValue
                ? JsonSerializer.SerializeToElement(new
                {
                    enabled = settings.ProtectionEnabled,
                    source,
                    scheduleOverrideUntilUtc = overrideValue,
                    changedAtUtc = changedAt,
                    localDate,
                })
                : JsonSerializer.SerializeToElement(new
                {
                    enabled = settings.ProtectionEnabled,
                    source,
                    changedAtUtc = changedAt,
                    localDate,
                });

            return await _sink
                .TryEnqueueAsync(
                    CloudEventTypes.ProtectionState,
                    payload,
                    clientEventId: null,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Cloud,
                $"Could not enqueue protection_state event ({ex.GetType().Name}).");
            return false;
        }
    }

    private static string MapSource(bool enabled, ProtectionSource source)
    {
        if (!enabled)
            return "none";

        return source switch
        {
            ProtectionSource.Schedule => "schedule",
            ProtectionSource.Remote => "remote",
            _ => "manual",
        };
    }
}
