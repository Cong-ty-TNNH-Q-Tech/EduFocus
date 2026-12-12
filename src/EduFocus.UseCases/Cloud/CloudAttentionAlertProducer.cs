using System.Text.Json;
using EduFocus.Domain.Attention;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Attention;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.UseCases.Cloud;

/// <summary>
/// Turns sustained Distracted/Absent streaks (and Stage-2 Drowsy fatigue streaks
/// with an explicit eye/yawn reason) into parent alerts (#88, #185). Only the
/// state, whitelisted reason code and duration are used; frames and images are
/// never touched, and legacy Stage-1 Drowsy (without fatigue reason), Focused,
/// CameraUnavailable and inference errors never alert.
/// </summary>
public sealed class CloudAttentionAlertProducer : IAttentionStateObserver
{
    public static readonly TimeSpan MinimumAlertDuration = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan RepeatAlertCooldown = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MinimumFatigueAlertDuration = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan FatigueAlertCooldown = TimeSpan.FromMinutes(15);

    private readonly ICloudEventSink _sink;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly object _gate = new();

    private AttentionState? _currentState;
    private string? _currentReason;
    private DateTimeOffset _stateStartedAtUtc;
    private DateTimeOffset? _lastStreakAlertAtUtc;
    private DateTimeOffset? _lastFatigueAlertAtUtc;

    public CloudAttentionAlertProducer(
        ICloudEventSink sink,
        IAppLogger logger,
        TimeProvider timeProvider)
    {
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public ValueTask OnStateObservedAsync(
        AttentionState? state,
        DateTimeOffset observedAtUtc,
        CancellationToken cancellationToken = default) =>
        OnStateObservedAsync(state, observedAtUtc, reason: null, cancellationToken);

    public async ValueTask OnStateObservedAsync(
        AttentionState? state,
        DateTimeOffset observedAtUtc,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        Alert? alert;
        lock (_gate)
        {
            if (state is null)
            {
                ResetCore();
                return;
            }

            var mappedReason = MapAlertReason(state.Value, reason);
            if (state != _currentState)
            {
                _currentState = state;
                _currentReason = mappedReason;
                _stateStartedAtUtc = observedAtUtc;
                _lastStreakAlertAtUtc = null;
                return;
            }

            if (mappedReason is not null)
            {
                _currentReason = mappedReason;
            }

            var duration = observedAtUtc - _stateStartedAtUtc;
            if (state is AttentionState.Distracted or AttentionState.Absent)
            {
                if (duration < MinimumAlertDuration)
                    return;

                if (_lastStreakAlertAtUtc is { } lastStreakAlert
                    && observedAtUtc - lastStreakAlert < RepeatAlertCooldown)
                {
                    return;
                }

                _lastStreakAlertAtUtc = observedAtUtc;
                var kindSlug = state == AttentionState.Distracted ? "distracted" : "absent";
                var bucket = Math.Max(0L, (duration - MinimumAlertDuration).Ticks / RepeatAlertCooldown.Ticks);
                var clientEventId = $"att-{kindSlug}-{_stateStartedAtUtc.ToUnixTimeSeconds()}-{bucket}";
                alert = new Alert(state.Value, _stateStartedAtUtc, (int)duration.TotalSeconds, _currentReason, clientEventId);
            }
            else if (state == AttentionState.Drowsy && _currentReason is not null)
            {
                if (duration < MinimumFatigueAlertDuration)
                    return;

                if (_lastFatigueAlertAtUtc is { } lastAlert
                    && observedAtUtc - lastAlert < FatigueAlertCooldown)
                {
                    return;
                }

                _lastFatigueAlertAtUtc = observedAtUtc;
                var bucket = Math.Max(0L, (duration - MinimumFatigueAlertDuration).Ticks / FatigueAlertCooldown.Ticks);
                var clientEventId = $"att-drowsy-{_stateStartedAtUtc.ToUnixTimeSeconds()}-{bucket}";
                alert = new Alert(state.Value, _stateStartedAtUtc, (int)duration.TotalSeconds, _currentReason, clientEventId);
            }
            else
            {
                return;
            }
        }

        try
        {
            var localDate = DateOnly.FromDateTime(
                TimeZoneInfo.ConvertTime(alert.StateStartedAtUtc, _timeProvider.LocalTimeZone).DateTime);

            var kind = alert.State switch
            {
                AttentionState.Distracted => "distracted",
                AttentionState.Absent => "absent",
                _ => "drowsy",
            };

            JsonElement payload = alert.Reason is null
                ? JsonSerializer.SerializeToElement(new
                {
                    kind,
                    localDate,
                    startedAtUtc = alert.StateStartedAtUtc,
                    durationSeconds = alert.DurationSeconds,
                })
                : JsonSerializer.SerializeToElement(new
                {
                    kind,
                    localDate,
                    startedAtUtc = alert.StateStartedAtUtc,
                    durationSeconds = alert.DurationSeconds,
                    reason = alert.Reason,
                });

            await _sink
                .TryEnqueueAsync(CloudEventTypes.AttentionAlert, payload, alert.ClientEventId, cancellationToken)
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
                $"Could not queue an attention alert ({ex.GetType().Name}).");
        }
    }

    private static string? MapAlertReason(AttentionState state, string? domainReason) =>
        (state, domainReason) switch
        {
            (AttentionState.Distracted, AttentionReasons.GazeOffScreenHorizontal or AttentionReasons.GazeDownOffScreen)
                => "gaze_off_screen",
            (AttentionState.Drowsy, AttentionReasons.FrequentYawning)
                => "frequent_yawning",
            (AttentionState.Drowsy, AttentionReasons.PerclosHigh or AttentionReasons.EyesClosedSustained)
                => "drowsy_eyes",
            _ => null,
        };

    private void ResetCore()
    {
        _currentState = null;
        _currentReason = null;
        _stateStartedAtUtc = default;
        _lastStreakAlertAtUtc = null;
    }

    private sealed record Alert(
        AttentionState State,
        DateTimeOffset StateStartedAtUtc,
        int DurationSeconds,
        string? Reason,
        string ClientEventId);
}
