using EduFocus.Cloud.Api.Push;
using EduFocus.Cloud.Api.Sync;
using EduFocus.Cloud.Contracts.Sync;
using EduFocus.Cloud.Data.Entities;
using SyncEventType = EduFocus.Cloud.Contracts.Sync.SyncEventType;

namespace EduFocus.Cloud.Tests;

public sealed class NotificationPlannerTests
{
    private static readonly DateOnly LocalDate = new(2026, 11, 17);

    [Fact]
    public void Attention_alerts_get_one_dedupe_key_per_event()
    {
        var alert = new AttentionAlertPayload(
            AttentionAlertKind.Distracted,
            LocalDate,
            DateTimeOffset.Parse("2026-11-17T10:00:00Z"),
            360);
        var validated = new ValidatedSyncEvent(
            SyncEventType.AttentionAlert,
            AttentionAlert: alert);

        var first = NotificationPlanner.ForAlert(validated, "event-1");
        var second = NotificationPlanner.ForAlert(validated, "event-2");

        Assert.NotNull(first);
        Assert.Equal("attention_alert:distracted:event-1", first.DedupeKey);
        Assert.NotEqual(first.DedupeKey, second!.DedupeKey);
        Assert.Equal(NotificationCategory.AttentionAlert, first.Category);
        Assert.Equal(LocalDate, first.LocalDate);
    }

    [Fact]
    public void Same_event_id_still_maps_to_the_same_dedupe_key()
    {
        var validated = new ValidatedSyncEvent(
            SyncEventType.AttentionAlert,
            AttentionAlert: new AttentionAlertPayload(
                AttentionAlertKind.Distracted,
                LocalDate,
                DateTimeOffset.Parse("2026-11-17T10:00:00Z"),
                360));

        var first = NotificationPlanner.ForAlert(validated, "event-1");
        var replay = NotificationPlanner.ForAlert(validated, "event-1");

        Assert.Equal(first!.DedupeKey, replay!.DedupeKey);
    }

    [Fact]
    public void Different_attention_kinds_do_not_share_dedupe_keys()
    {
        var occurredAt = DateTimeOffset.Parse("2026-11-17T10:01:00Z");
        var distracted = NotificationPlanner.ForAlert(
            new ValidatedSyncEvent(
                SyncEventType.AttentionAlert,
                AttentionAlert: new AttentionAlertPayload(
                    AttentionAlertKind.Distracted, LocalDate, occurredAt, 360)),
            "event-1");
        var absent = NotificationPlanner.ForAlert(
            new ValidatedSyncEvent(
                SyncEventType.AttentionAlert,
                AttentionAlert: new AttentionAlertPayload(
                    AttentionAlertKind.Absent, LocalDate, occurredAt, 360)),
            "event-1");

        Assert.NotEqual(distracted!.DedupeKey, absent!.DedupeKey);
    }

    [Fact]
    public void Protection_off_keys_include_source_and_event()
    {
        var parent = new ValidatedSyncEvent(
            SyncEventType.ProtectionOff,
            ProtectionOff: new ProtectionOffPayload(ProtectionOffSource.Parent, LocalDate));
        var schedule = new ValidatedSyncEvent(
            SyncEventType.ProtectionOff,
            ProtectionOff: new ProtectionOffPayload(ProtectionOffSource.Schedule, LocalDate));

        var first = NotificationPlanner.ForAlert(parent, "event-1");
        var second = NotificationPlanner.ForAlert(parent, "event-2");
        var otherSource = NotificationPlanner.ForAlert(schedule, "event-1");

        Assert.Equal("protection_off:parent:event-1", first!.DedupeKey);
        Assert.NotEqual(first.DedupeKey, second!.DedupeKey);
        Assert.NotEqual(first.DedupeKey, otherSource!.DedupeKey);
    }

    [Fact]
    public void Security_alert_keys_include_kind_and_event()
    {
        var validated = new ValidatedSyncEvent(
            SyncEventType.SecurityAlert,
            SecurityAlert: new SecurityAlertPayload(SecurityAlertKind.ClockJump, LocalDate));

        var first = NotificationPlanner.ForAlert(validated, "event-1");
        var second = NotificationPlanner.ForAlert(validated, "event-2");

        Assert.Equal("security_alert:clock_jump:event-1", first!.DedupeKey);
        Assert.NotEqual(first.DedupeKey, second!.DedupeKey);
    }

    [Fact]
    public void Blocked_attempts_get_one_dedupe_key_per_event()
    {
        var validated = new ValidatedSyncEvent(
            SyncEventType.BlockedAttempt,
            BlockedAttempt: new BlockedAttemptPayload(LocalDate));

        var first = NotificationPlanner.ForAlert(validated, "event-1");
        var second = NotificationPlanner.ForAlert(validated, "event-2");

        Assert.Equal("blocked_attempt:event-1", first!.DedupeKey);
        Assert.NotEqual(first.DedupeKey, second!.DedupeKey);
        Assert.Equal(NotificationCategory.BlockedAttempt, first.Category);
        Assert.Equal(LocalDate, first.LocalDate);
    }

    [Fact]
    public void Activity_alerts_coalesce_per_minute()
    {
        var firstMinute = new ValidatedSyncEvent(
            SyncEventType.ActivityEvent,
            ActivityEvent: new ActivityEventPayload(
                Guid.NewGuid(),
                LocalDate,
                ActivityEventKind.Website,
                "youtube.com",
                ActivityEventCategory.Distraction,
                DateTimeOffset.Parse("2026-11-17T10:00:10Z")));
        var sameMinute = new ValidatedSyncEvent(
            SyncEventType.ActivityEvent,
            ActivityEvent: new ActivityEventPayload(
                Guid.NewGuid(),
                LocalDate.AddDays(-1),
                ActivityEventKind.App,
                "Code.exe",
                ActivityEventCategory.Study,
                DateTimeOffset.Parse("2026-11-17T10:00:50Z")));
        var nextMinute = new ValidatedSyncEvent(
            SyncEventType.ActivityEvent,
            ActivityEvent: new ActivityEventPayload(
                Guid.NewGuid(),
                LocalDate,
                ActivityEventKind.App,
                "Code.exe",
                ActivityEventCategory.Study,
                DateTimeOffset.Parse("2026-11-17T10:01:00Z")));

        var first = NotificationPlanner.ForAlert(firstMinute, "event-1");
        var second = NotificationPlanner.ForAlert(sameMinute, "event-2");
        var third = NotificationPlanner.ForAlert(nextMinute, "event-3");

        Assert.Equal("activity_alert:202611171000", first!.DedupeKey);
        Assert.Equal(first.DedupeKey, second!.DedupeKey);
        Assert.NotEqual(first.DedupeKey, third!.DedupeKey);
        Assert.Equal(NotificationCategory.ActivityAlert, first.Category);
    }

    [Fact]
    public void Session_reports_get_one_key_per_session_with_reference()
    {
        var sessionId = Guid.NewGuid();
        var referenceId = Guid.NewGuid();

        var planned = NotificationPlanner.SessionReport(LocalDate, sessionId, referenceId);

        Assert.Equal($"session_report:{sessionId:N}", planned.DedupeKey);
        Assert.Equal(NotificationCategory.SessionActivityReport, planned.Category);
        Assert.Equal(referenceId, planned.ReferenceId);
        Assert.Equal(LocalDate, planned.LocalDate);
    }

    [Fact]
    public void Daily_summary_dedupes_per_family_and_date()
    {
        var planned = NotificationPlanner.DailySummary(LocalDate);

        Assert.Equal("daily_summary:20261117", planned.DedupeKey);
        Assert.Equal(NotificationCategory.DailySummary, planned.Category);
        Assert.Equal(LocalDate, planned.LocalDate);
    }

    [Fact]
    public void Daily_summary_events_do_not_plan_alerts()
    {
        var validated = new ValidatedSyncEvent(
            SyncEventType.DailySummary,
            DailySummary: new DailySummaryPayload(
                LocalDate, null, DateTimeOffset.UtcNow, 1, 60, 60, 0, 0, 60, 60, 60, 0, 0, 0, 0, 100, 100));

        Assert.Null(NotificationPlanner.ForAlert(validated, "summary-1"));
    }
}
