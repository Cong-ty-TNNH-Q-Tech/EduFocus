using EduFocus.Domain.Enums;
using EduFocus.Domain.ValueObjects;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.UseCases.Cloud;
using EduFocus.UseCases.Tests.TestSupport;
using FluentAssertions;

namespace EduFocus.UseCases.Tests.Cloud;

public sealed class CloudActivityEventProducerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 17, 20, 30, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo UtcPlus7 = TimeZoneInfo.CreateCustomTimeZone(
        "EduFocus/Test-UTC7",
        TimeSpan.FromHours(7),
        "EduFocus Test UTC+7",
        "EduFocus Test UTC+7");

    [Fact]
    public async Task Publishes_one_event_per_app_or_website_and_prefers_the_website()
    {
        var harness = new Harness();
        var sessionId = StudySessionId.New();

        var first = await harness.Producer.TryPublishAsync(
            sessionId,
            "chrome.exe",
            DomainName.Parse("youtube.com"),
            ActivityCategory.Distraction,
            Now.UtcDateTime);

        first.Should().BeTrue();
        var queued = harness.Sink.Enqueued.Should().ContainSingle().Subject;
        queued.Type.Should().Be(CloudEventTypes.ActivityEvent);
        queued.ClientEventId.Should().StartWith($"act:{sessionId.Value:N}:w:");
        queued.Payload.GetProperty("kind").GetString().Should().Be("website");
        queued.Payload.GetProperty("name").GetString().Should().Be("youtube.com");
        queued.Payload.GetProperty("category").GetString().Should().Be("distraction");
        queued.Payload.GetProperty("sessionId").GetGuid().Should().Be(sessionId.Value);
        queued.Payload.GetProperty("localDate").GetString().Should().Be("2026-11-18");

        var duplicate = await harness.Producer.TryPublishAsync(
            sessionId,
            "youtube.com",
            null,
            ActivityCategory.Distraction,
            Now.AddSeconds(1).UtcDateTime);

        duplicate.Should().BeFalse();
        harness.Sink.Enqueued.Should().ContainSingle();
    }

    [Fact]
    public async Task A_new_session_resets_the_dedupe_set()
    {
        var harness = new Harness();
        var firstSession = StudySessionId.New();

        await harness.Producer.TryPublishAsync(
            firstSession,
            "Code.exe",
            null,
            ActivityCategory.Study,
            Now.UtcDateTime);

        var secondSession = StudySessionId.New();
        var published = await harness.Producer.TryPublishAsync(
            secondSession,
            "Code.exe",
            null,
            ActivityCategory.Study,
            Now.AddMinutes(1).UtcDateTime);

        published.Should().BeTrue();
        harness.Sink.Enqueued.Should().HaveCount(2);
    }

    [Fact]
    public async Task Missing_names_and_rejected_sinks_do_not_poison_the_dedupe_set()
    {
        var harness = new Harness();
        var sessionId = StudySessionId.New();

        (await harness.Producer.TryPublishAsync(
            sessionId,
            "   ",
            null,
            ActivityCategory.Neutral,
            Now.UtcDateTime)).Should().BeFalse();

        harness.Sink.Result = false;
        (await harness.Producer.TryPublishAsync(
            sessionId,
            "Code.exe",
            null,
            ActivityCategory.Study,
            Now.UtcDateTime)).Should().BeFalse();

        harness.Sink.Result = true;
        var retried = await harness.Producer.TryPublishAsync(
            sessionId,
            "Code.exe",
            null,
            ActivityCategory.Study,
            Now.AddSeconds(1).UtcDateTime);

        retried.Should().BeTrue();
        harness.Sink.Enqueued.Should().ContainSingle();
    }

    [Fact]
    public async Task Sink_failures_are_logged_and_swallowed()
    {
        var harness = new Harness();
        harness.Sink.Throw = true;

        var published = await harness.Producer.TryPublishAsync(
            StudySessionId.New(),
            "Code.exe",
            null,
            ActivityCategory.Study,
            Now.UtcDateTime);

        published.Should().BeFalse();
        harness.Logger.Warnings.Should().ContainSingle()
            .Which.Should().Contain(nameof(InvalidOperationException));
    }

    private sealed class Harness
    {
        public Harness()
        {
            Producer = new CloudActivityEventProducer(
                Sink,
                Logger,
                new ManualTimeProvider(Now, UtcPlus7));
        }

        public RecordingCloudEventSink Sink { get; } = new();

        public RecordingLogger Logger { get; } = new();

        public CloudActivityEventProducer Producer { get; }
    }
}
