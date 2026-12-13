using System.Text.Json;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.ValueObjects;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.UseCases.Cloud;
using EduFocus.UseCases.Tests.TestSupport;
using FluentAssertions;

namespace EduFocus.UseCases.Tests.Cloud;

public sealed class CloudSessionActivityReportProducerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 17, 20, 30, 0, TimeSpan.Zero);
    private static readonly TimeZoneInfo UtcPlus7 = TimeZoneInfo.CreateCustomTimeZone(
        "EduFocus/Test-UTC7",
        TimeSpan.FromHours(7),
        "EduFocus Test UTC+7",
        "EduFocus Test UTC+7");

    [Fact]
    public async Task Publishes_a_deterministic_report_with_apps_and_websites()
    {
        var harness = new Harness();
        var session = CompletedSession(Now.AddHours(-1));
        harness.Sessions.Sessions.Add(session);
        harness.Samples.ActivitySummary = new SessionActivitySummary(
            [new SessionActivityItem("Code.exe", 300), new SessionActivityItem("Discord.exe", 100)],
            [new SessionActivityItem("youtube.com", 200)],
            AppsTruncated: true,
            WebsitesTruncated: false,
            TotalSeconds: 600);

        var published = await harness.Producer.TryPublishAsync(session.Id);

        published.Should().BeTrue();
        var queued = harness.Sink.Enqueued.Should().ContainSingle().Subject;
        queued.Type.Should().Be(CloudEventTypes.SessionActivityReport);
        queued.ClientEventId.Should().Be($"session-report:{session.Id.Value:N}");

        var payload = queued.Payload;
        payload.EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo(
        [
            "sessionId",
            "localDate",
            "startedAtUtc",
            "endedAtUtc",
            "status",
            "trigger",
            "trackedSeconds",
            "apps",
            "websites",
            "appsTruncated",
            "websitesTruncated",
            "yawnCount",
            "drowsySeconds",
            "gazeDistractedSeconds",
        ]);
        payload.GetProperty("sessionId").GetGuid().Should().Be(session.Id.Value);
        payload.GetProperty("status").GetString().Should().Be("completed");
        payload.GetProperty("trigger").GetString().Should().Be("manual");
        payload.GetProperty("trackedSeconds").GetInt32().Should().Be(600);
        payload.GetProperty("appsTruncated").GetBoolean().Should().BeTrue();
        payload.GetProperty("websitesTruncated").GetBoolean().Should().BeFalse();
        payload.GetProperty("yawnCount").GetInt32().Should().Be(2);
        payload.GetProperty("drowsySeconds").GetInt32().Should().Be(45);
        payload.GetProperty("gazeDistractedSeconds").GetInt32().Should().Be(95);
        payload.GetProperty("apps")[0].GetProperty("name").GetString().Should().Be("Code.exe");
        payload.GetProperty("websites")[0].GetProperty("name").GetString().Should().Be("youtube.com");
    }

    [Fact]
    public async Task Skips_active_sessions_duplicates_and_unknown_ids()
    {
        var harness = new Harness();
        var active = StudySession.Start(
            Now.AddHours(-1).UtcDateTime,
            DateOnly.FromDateTime(Now.AddHours(-1).UtcDateTime),
            SessionTrigger.Manual,
            monitoringEnabled: true);
        harness.Sessions.Sessions.Add(active);

        (await harness.Producer.TryPublishAsync(active.Id)).Should().BeFalse();

        var completed = CompletedSession(Now.AddHours(-2));
        harness.Sessions.Sessions.Add(completed);
        harness.Outbox.Items.Add(CloudOutboxEvent.Create(
            $"session-report:{completed.Id.Value:N}",
            CloudEventTypes.SessionActivityReport,
            "{}",
            Now.UtcDateTime));

        (await harness.Producer.TryPublishAsync(completed.Id)).Should().BeFalse();
        (await harness.Producer.TryPublishAsync(StudySessionId.New())).Should().BeFalse();
        harness.Sink.Enqueued.Should().BeEmpty();
    }

    [Fact]
    public async Task Catch_up_publishes_recently_ended_sessions_only()
    {
        var harness = new Harness();
        var recent = CompletedSession(Now.AddHours(-1));
        var older = CompletedSession(Now.AddHours(-3));
        var stale = CompletedSession(Now.AddHours(-30));
        harness.Sessions.Sessions.AddRange(recent, older, stale);

        var queued = await harness.Producer.TryPublishRecentAsync();

        queued.Should().Be(2);
        harness.Sink.Enqueued.Select(item => item.ClientEventId).Should().BeEquivalentTo(
            [$"session-report:{recent.Id.Value:N}", $"session-report:{older.Id.Value:N}"]);
    }

    [Fact]
    public async Task Skips_sessions_that_started_before_activity_sharing_consent()
    {
        var harness = new Harness();
        harness.Links.Stored = CloudTestData.LinkedWithActivitySharing(Now.AddHours(-1).UtcDateTime);
        var session = CompletedSession(Now.AddHours(-1));
        harness.Sessions.Sessions.Add(session);

        (await harness.Producer.TryPublishAsync(session.Id)).Should().BeFalse();
        (await harness.Producer.TryPublishRecentAsync()).Should().Be(0);
        harness.Sink.Enqueued.Should().BeEmpty();
    }

    [Fact]
    public async Task Skips_reports_when_activity_sharing_consent_is_revoked()
    {
        var harness = new Harness();
        harness.Links.Stored!.RevokeActivitySharingConsent(Now.AddDays(-1).UtcDateTime);
        var session = CompletedSession(Now.AddHours(-1));
        harness.Sessions.Sessions.Add(session);

        (await harness.Producer.TryPublishAsync(session.Id)).Should().BeFalse();
        (await harness.Producer.TryPublishRecentAsync()).Should().Be(0);
        harness.Sink.Enqueued.Should().BeEmpty();
    }

    [Fact]
    public async Task Truncates_the_report_to_the_outbox_payload_limit()
    {
        var harness = new Harness();
        var session = CompletedSession(Now.AddHours(-1));
        harness.Sessions.Sessions.Add(session);
        var apps = Enumerable.Range(0, CloudActivityLimits.MaxItemsPerKind)
            .Select(index => new SessionActivityItem(
                $"{index:D3}{new string('\\', 124)}",
                300 - index))
            .ToList();
        harness.Samples.ActivitySummary = new SessionActivitySummary(
            apps,
            [],
            AppsTruncated: false,
            WebsitesTruncated: false,
            TotalSeconds: 600);

        (await harness.Producer.TryPublishAsync(session.Id)).Should().BeTrue();

        var queued = harness.Sink.Enqueued.Should().ContainSingle().Subject;
        queued.Payload.GetRawText().Length.Should().BeLessThanOrEqualTo(CloudOutboxEvent.MaxPayloadLength);
        queued.Payload.GetProperty("appsTruncated").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Repository_and_sink_failures_are_logged_and_swallowed()
    {
        var harness = new Harness();
        var session = CompletedSession(Now.AddHours(-1));
        harness.Sessions.Sessions.Add(session);
        harness.Sink.Throw = true;

        (await harness.Producer.TryPublishAsync(session.Id)).Should().BeFalse();
        harness.Logger.Warnings.Should().ContainSingle()
            .Which.Should().Contain(nameof(InvalidOperationException));

        harness.Sink.Throw = false;
        harness.Samples.ThrowOnGetSummary = true;

        (await harness.Producer.TryPublishAsync(session.Id)).Should().BeFalse();
        harness.Logger.Warnings.Should().HaveCount(2);
    }

    [Fact]
    public async Task Skips_zero_second_interrupted_sessions_normalizes_sub_30s_ended_timestamps_and_merges_truncated_128_char_domains()
    {
        var harness = new Harness();
        var t0 = Now.AddMinutes(-5).UtcDateTime;

        // 1. 0-second interrupted session (service stopped before first heartbeat with 0 activity) -> skipped
        var emptyInterrupted = StudySession.Start(t0, DateOnly.FromDateTime(t0), SessionTrigger.Manual, monitoringEnabled: false);
        emptyInterrupted.Interrupt();
        harness.Sessions.Sessions.Add(emptyInterrupted);
        harness.Samples.ActivitySummary = new SessionActivitySummary([], [], false, false, TotalSeconds: 0);

        (await harness.Producer.TryPublishAsync(emptyInterrupted.Id)).Should().BeFalse();
        harness.Sink.Enqueued.Should().BeEmpty();

        // 2. Sub-30s interrupted session (EndedAtUtc == StartedAtUtc) WITH 14s activity & two >128-char domains sharing a 128-char prefix
        var activeInterrupted = StudySession.Start(t0, DateOnly.FromDateTime(t0), SessionTrigger.Manual, monitoringEnabled: true);
        activeInterrupted.Interrupt();
        harness.Sessions.Sessions.Add(activeInterrupted);

        var shared128Prefix = new string('a', 116) + ".example.com"; // exact 128 chars
        var longDomainA = shared128Prefix + ".vn";
        var longDomainB = shared128Prefix.ToUpperInvariant() + ".org";
        harness.Samples.ActivitySummary = new SessionActivitySummary(
            [new SessionActivityItem("Code.exe", 14)],
            [new SessionActivityItem(longDomainA, 8), new SessionActivityItem(longDomainB, 6)],
            AppsTruncated: false,
            WebsitesTruncated: false,
            TotalSeconds: 14);

        (await harness.Producer.TryPublishAsync(activeInterrupted.Id)).Should().BeTrue();
        var payload = harness.Sink.Enqueued.Should().ContainSingle().Subject.Payload;
        var started = payload.GetProperty("startedAtUtc").GetDateTime();
        var ended = payload.GetProperty("endedAtUtc").GetDateTime();
        ended.Should().Be(started.AddSeconds(14));

        var websites = payload.GetProperty("websites");
        websites.GetArrayLength().Should().Be(1);
        websites[0].GetProperty("seconds").GetInt32().Should().Be(14);
    }

    private static StudySession CompletedSession(DateTimeOffset endedAtUtc)
    {
        var session = StudySession.Start(
            endedAtUtc.AddMinutes(-30).UtcDateTime,
            DateOnly.FromDateTime(endedAtUtc.UtcDateTime),
            SessionTrigger.Manual,
            monitoringEnabled: true);
        session.IncrementYawnCount(endedAtUtc.AddMinutes(-20).UtcDateTime);
        session.IncrementYawnCount(endedAtUtc.AddMinutes(-15).UtcDateTime);
        session.AddAttentionSeconds(EduFocus.Domain.Attention.AttentionState.Drowsy, 45, endedAtUtc.AddMinutes(-12).UtcDateTime);
        session.AddGazeDistractedSeconds(95, endedAtUtc.AddMinutes(-10).UtcDateTime);
        session.Complete(endedAtUtc.UtcDateTime);
        return session;
    }

    private sealed class Harness
    {
        public Harness()
        {
            Links.Stored = CloudTestData.LinkedWithActivitySharing(Now.AddDays(-2).UtcDateTime);
            Producer = new CloudSessionActivityReportProducer(
                Sessions,
                Samples,
                Outbox,
                Links,
                Sink,
                Logger,
                new ManualTimeProvider(Now, UtcPlus7));
        }

        public FakeStudySessionRepository Sessions { get; } = new();

        public FakeActivitySampleRepository Samples { get; } = new();

        public FakeCloudOutboxRepository Outbox { get; } = new();

        public FakeCloudLinkRepository Links { get; } = new();

        public RecordingCloudEventSink Sink { get; } = new();

        public RecordingLogger Logger { get; } = new();

        public CloudSessionActivityReportProducer Producer { get; }
    }
}
