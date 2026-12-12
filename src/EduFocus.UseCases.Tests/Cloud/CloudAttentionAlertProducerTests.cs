using EduFocus.Domain.Attention;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.UseCases.Cloud;
using EduFocus.UseCases.Tests.TestSupport;
using FluentAssertions;

namespace EduFocus.UseCases.Tests.Cloud;

public sealed class CloudAttentionAlertProducerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 17, 20, 0, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo UtcPlus7 = TimeZoneInfo.CreateCustomTimeZone(
        "EduFocus/Test-UTC7",
        TimeSpan.FromHours(7),
        "EduFocus Test UTC+7",
        "EduFocus Test UTC+7");

    [Fact]
    public async Task Streaks_under_five_minutes_do_not_alert()
    {
        var harness = new Harness();

        await harness.ObserveAsync(AttentionState.Distracted, minutes: 0);
        await harness.ObserveAsync(AttentionState.Distracted, minutes: 4);

        harness.Sink.Enqueued.Should().BeEmpty();
    }

    [Fact]
    public async Task Five_continuous_minutes_queue_a_distracted_alert()
    {
        var harness = new Harness();

        await harness.ObserveAsync(AttentionState.Distracted, minutes: 0);
        await harness.ObserveAsync(AttentionState.Distracted, minutes: 5);

        var queued = harness.Sink.Enqueued.Should().ContainSingle().Subject;
        queued.Type.Should().Be(CloudEventTypes.AttentionAlert);
        queued.ClientEventId.Should().Be($"att-distracted-{Now.ToUnixTimeSeconds()}-0");
        queued.Payload.EnumerateObject().Select(property => property.Name)
            .Should().BeEquivalentTo(["kind", "localDate", "startedAtUtc", "durationSeconds"]);
        queued.Payload.GetProperty("kind").GetString().Should().Be("distracted");
        queued.Payload.GetProperty("localDate").GetString().Should().Be("2026-11-18");
        queued.Payload.GetProperty("startedAtUtc").GetDateTimeOffset().Should().Be(Now);
        queued.Payload.GetProperty("durationSeconds").GetInt32().Should().Be(300);
    }

    [Fact]
    public async Task Absent_streaks_report_the_absent_kind()
    {
        var harness = new Harness();

        await harness.ObserveAsync(AttentionState.Absent, minutes: 0);
        await harness.ObserveAsync(AttentionState.Absent, minutes: 10);

        var queued = harness.Sink.Enqueued.Should().ContainSingle().Subject;
        queued.Payload.GetProperty("kind").GetString().Should().Be("absent");
        queued.Payload.GetProperty("durationSeconds").GetInt32().Should().Be(600);
    }

    [Fact]
    public async Task Sustained_1hz_streak_throttles_alerts_with_15_minute_repeat_cooldown_and_deterministic_client_event_ids()
    {
        var harness = new Harness();

        await harness.ObserveAsync(AttentionState.Distracted, minutes: 0);

        // Simulate 901 consecutive 1-Hz samples from 5m00s (300s) to 20m00s (1200s):
        // MUST emit ONLY 2 alerts (at 300s and 1200s), never 901 outbox events!
        for (var sec = 300; sec <= 1_200; sec++)
        {
            await harness.Producer.OnStateObservedAsync(AttentionState.Distracted, Now.AddSeconds(sec));
        }

        harness.Sink.Enqueued.Should().HaveCount(2);
        harness.Sink.Enqueued[0].Payload.GetProperty("durationSeconds").GetInt32().Should().Be(300);
        harness.Sink.Enqueued[0].ClientEventId.Should().Be($"att-distracted-{Now.ToUnixTimeSeconds()}-0");
        harness.Sink.Enqueued[1].Payload.GetProperty("durationSeconds").GetInt32().Should().Be(1_200);
        harness.Sink.Enqueued[1].ClientEventId.Should().Be($"att-distracted-{Now.ToUnixTimeSeconds()}-1");
    }

    [Fact]
    public async Task Other_states_never_alert_however_long_they_last()
    {
        var harness = new Harness();

        await harness.ObserveAsync(AttentionState.Focused, minutes: 0);
        await harness.ObserveAsync(AttentionState.Focused, minutes: 30);
        await harness.ObserveAsync(AttentionState.Drowsy, minutes: 30);
        await harness.ObserveAsync(AttentionState.Drowsy, minutes: 60);
        await harness.ObserveAsync(AttentionState.CameraUnavailable, minutes: 60);
        await harness.ObserveAsync(AttentionState.CameraUnavailable, minutes: 90);

        harness.Sink.Enqueued.Should().BeEmpty();
    }

    [Fact]
    public async Task A_state_change_restarts_the_streak()
    {
        var harness = new Harness();

        await harness.ObserveAsync(AttentionState.Distracted, minutes: 0);
        await harness.ObserveAsync(AttentionState.Distracted, minutes: 4);
        await harness.ObserveAsync(AttentionState.Focused, minutes: 5);
        await harness.ObserveAsync(AttentionState.Distracted, minutes: 6);
        await harness.ObserveAsync(AttentionState.Distracted, minutes: 10);

        harness.Sink.Enqueued.Should().BeEmpty();

        await harness.ObserveAsync(AttentionState.Distracted, minutes: 12);

        harness.Sink.Enqueued.Should().ContainSingle()
            .Which.Payload.GetProperty("durationSeconds").GetInt32().Should().Be(360);
    }

    [Fact]
    public async Task A_pause_resets_the_streak()
    {
        var harness = new Harness();

        await harness.ObserveAsync(AttentionState.Distracted, minutes: 0);
        await harness.ObserveAsync(AttentionState.Distracted, minutes: 4);
        await harness.ObserveAsync(null, minutes: 5);
        await harness.ObserveAsync(AttentionState.Distracted, minutes: 6);
        await harness.ObserveAsync(AttentionState.Distracted, minutes: 10);

        harness.Sink.Enqueued.Should().BeEmpty();
    }

    [Fact]
    public async Task Sink_failures_are_logged_and_swallowed()
    {
        var harness = new Harness();
        harness.Sink.Throw = true;

        await harness.ObserveAsync(AttentionState.Distracted, minutes: 0);
        Func<Task> act = async () => await harness.ObserveAsync(AttentionState.Distracted, minutes: 5);

        await act.Should().NotThrowAsync();
        harness.Logger.Warnings.Should().ContainSingle()
            .Which.Should().Contain(nameof(InvalidOperationException));
    }

    [Fact]
    public async Task Gaze_distracted_streak_includes_gaze_off_screen_reason()
    {
        var harness = new Harness();

        await harness.ObserveWithReasonAsync(AttentionState.Distracted, 0, AttentionReasons.GazeOffScreenHorizontal);
        await harness.ObserveWithReasonAsync(AttentionState.Distracted, 5, AttentionReasons.GazeOffScreenHorizontal);

        var queued = harness.Sink.Enqueued.Should().ContainSingle().Subject;
        queued.Payload.GetProperty("kind").GetString().Should().Be("distracted");
        queued.Payload.GetProperty("reason").GetString().Should().Be("gaze_off_screen");
    }

    [Fact]
    public async Task Stage2_frequent_yawning_drowsy_streak_alerts_with_cooldown()
    {
        var harness = new Harness();

        await harness.ObserveWithReasonAsync(AttentionState.Drowsy, 0, AttentionReasons.FrequentYawning);
        await harness.ObserveWithReasonAsync(AttentionState.Drowsy, 1, AttentionReasons.FrequentYawning);
        await harness.ObserveWithReasonAsync(AttentionState.Drowsy, 2, AttentionReasons.FrequentYawning);

        var queued = harness.Sink.Enqueued.Should().ContainSingle().Subject;
        queued.Payload.GetProperty("kind").GetString().Should().Be("drowsy");
        queued.Payload.GetProperty("reason").GetString().Should().Be("frequent_yawning");
        queued.Payload.GetProperty("durationSeconds").GetInt32().Should().Be(60);

        await harness.ObserveWithReasonAsync(AttentionState.Drowsy, 17, AttentionReasons.FrequentYawning);
        harness.Sink.Enqueued.Should().HaveCount(2);
    }

    private sealed class Harness
    {
        public Harness()
        {
            Producer = new CloudAttentionAlertProducer(
                Sink,
                Logger,
                new ManualTimeProvider(Now, UtcPlus7));
        }

        public RecordingCloudEventSink Sink { get; } = new();

        public RecordingLogger Logger { get; } = new();

        public CloudAttentionAlertProducer Producer { get; }

        public ValueTask ObserveAsync(AttentionState? state, int minutes) =>
            Producer.OnStateObservedAsync(state, Now.AddMinutes(minutes));

        public ValueTask ObserveWithReasonAsync(AttentionState? state, int minutes, string? reason) =>
            Producer.OnStateObservedAsync(state, Now.AddMinutes(minutes), reason);
    }
}
