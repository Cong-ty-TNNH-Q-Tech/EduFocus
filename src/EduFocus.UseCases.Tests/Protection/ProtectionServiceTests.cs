using EduFocus.Domain.Attention;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Ports.Protection;
using EduFocus.Ports.Security;
using EduFocus.UseCases.Tests.TestSupport;
using FluentAssertions;

namespace EduFocus.UseCases.Tests.Protection;

public sealed class ProtectionServiceTests
{
    [Fact]
    public async Task Enabling_requires_an_authenticated_parent()
    {
        var harness = new ProtectionHarness();

        var act = () => harness.Service.EnableAsync();

        await act.Should().ThrowAsync<ParentAuthorizationException>();
        harness.Engine.ApplyCount.Should().Be(0);
        harness.Sessions.Sessions.Should().BeEmpty();
        harness.SettingsRow.ProtectionEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Enabling_applies_engine_starts_session_and_audits()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        harness.SettingsRow.SetScheduleOverrideUntil(
            ProtectionHarness.Start.UtcDateTime.AddHours(1),
            ProtectionHarness.Start.UtcDateTime);

        var result = await harness.Service.EnableAsync();

        result.Changed.Should().BeTrue();
        result.Status.IsEnabled.Should().BeTrue();
        result.Status.ActiveSessionStartedAtUtc.Should().Be(ProtectionHarness.Start.UtcDateTime);
        result.Warnings.Should().BeEmpty();

        harness.SettingsRow.ProtectionEnabled.Should().BeTrue();
        harness.SettingsRow.ScheduleOverrideUntilUtc.Should().BeNull();
        harness.Engine.ApplyCount.Should().Be(1);

        var session = harness.Sessions.Active;
        session.Should().NotBeNull();
        session!.Trigger.Should().Be(SessionTrigger.Manual);
        session.MonitoringEnabled.Should().BeTrue();

        harness.Audits.Entries.Should().ContainSingle(x =>
            x.EventType == AuditEventType.ProtectionOn && x.Actor == AuditActor.Parent);
    }

    [Fact]
    public async Task Enabling_twice_is_idempotent()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();

        var first = await harness.Service.EnableAsync();
        var sessionId = harness.Sessions.Active!.Id;
        var second = await harness.Service.EnableAsync();

        first.Changed.Should().BeTrue();
        second.Changed.Should().BeFalse();
        harness.Sessions.Sessions.Should().ContainSingle();
        harness.Sessions.Active!.Id.Should().Be(sessionId);
        harness.Settings.UpdateCount.Should().Be(1);
        harness.Audits.Entries.Count(x => x.EventType == AuditEventType.ProtectionOn).Should().Be(1);
    }

    [Fact]
    public async Task Disabling_requires_an_authenticated_parent()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();
        harness.Session.Lock();

        var act = () => harness.Service.DisableAsync();

        await act.Should().ThrowAsync<ParentAuthorizationException>();
        harness.SettingsRow.ProtectionEnabled.Should().BeTrue();
        harness.Sessions.Active.Should().NotBeNull();
        harness.Engine.RemoveCount.Should().Be(0);
    }

    [Fact]
    public async Task Disabling_removes_engine_completes_session_and_audits()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();
        harness.Clock.Advance(TimeSpan.FromMinutes(30));
        harness.Session.Authenticate();

        var result = await harness.Service.DisableAsync();

        result.Changed.Should().BeTrue();
        result.Status.IsEnabled.Should().BeFalse();
        result.Status.ActiveSessionStartedAtUtc.Should().BeNull();

        harness.SettingsRow.ProtectionEnabled.Should().BeFalse();
        harness.Engine.RemoveCount.Should().Be(1);
        harness.Sessions.Active.Should().BeNull();

        harness.Sessions.Sessions.Should().ContainSingle();
        var session = harness.Sessions.Sessions[0];
        session.Status.Should().Be(StudySessionStatus.Completed);
        session.EndedAtUtc.Should().Be(ProtectionHarness.Start.UtcDateTime.AddMinutes(30));

        harness.Audits.Entries.Select(x => x.EventType).Should().Equal(
            AuditEventType.ProtectionOn,
            AuditEventType.ProtectionOff);
    }

    [Fact]
    public async Task Disabling_twice_is_idempotent()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();
        await harness.Service.DisableAsync();

        var second = await harness.Service.DisableAsync();

        second.Changed.Should().BeFalse();
        harness.Engine.RemoveCount.Should().Be(1);
        harness.Settings.UpdateCount.Should().Be(2);
    }

    [Fact]
    public async Task Disabling_when_settings_off_but_engine_still_active_reconciles_cleanup()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        harness.SettingsRow.ProtectionEnabled.Should().BeFalse();
        harness.Engine.IsActive = true;

        var result = await harness.Service.DisableAsync();

        result.Changed.Should().BeTrue();
        result.Status.IsEnabled.Should().BeFalse();
        harness.Engine.ReconcileCount.Should().Be(1);
        harness.Engine.LastReconcileActive.Should().BeFalse();
        harness.Engine.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Engine_apply_failure_keeps_protection_off()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        harness.Engine.ThrowOnApply = true;

        var act = () => harness.Service.EnableAsync();

        await act.Should().ThrowAsync<ProtectionEngineException>();
        harness.SettingsRow.ProtectionEnabled.Should().BeFalse();
        harness.Sessions.Sessions.Should().BeEmpty();
        harness.Audits.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task Session_save_failure_rolls_back_the_engine()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        harness.Sessions.ThrowOnAdd = true;

        var act = () => harness.Service.EnableAsync();

        await act.Should().ThrowAsync<InvalidOperationException>();
        harness.Engine.RemoveCount.Should().Be(1);
        harness.SettingsRow.ProtectionEnabled.Should().BeFalse();
        harness.Audits.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task Engine_remove_failure_keeps_protection_on()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();
        harness.Engine.ThrowOnRemove = true;

        var act = () => harness.Service.DisableAsync();

        await act.Should().ThrowAsync<ProtectionEngineException>();
        harness.SettingsRow.ProtectionEnabled.Should().BeTrue();
        harness.Sessions.Active.Should().NotBeNull();
        harness.Audits.Entries.Select(x => x.EventType).Should().Equal(AuditEventType.ProtectionOn);
    }

    [Fact]
    public async Task Reconcile_with_protection_on_interrupts_stale_session_and_recovers()
    {
        var harness = new ProtectionHarness();
        harness.SettingsRow.EnableProtection(ProtectionHarness.Start.UtcDateTime);
        var stale = StudySession.Start(
            ProtectionHarness.Start.UtcDateTime,
            new DateOnly(2026, 10, 29),
            SessionTrigger.Manual,
            monitoringEnabled: true);
        harness.Sessions.Sessions.Add(stale);
        harness.Engine.Warnings = ["Block page port is busy."];
        harness.Clock.Advance(TimeSpan.FromMinutes(10));

        var result = await harness.Service.ReconcileAsync();

        stale.Status.Should().Be(StudySessionStatus.Interrupted);
        stale.EndedAtUtc.Should().Be(ProtectionHarness.Start.UtcDateTime);

        result.Changed.Should().BeTrue();
        result.Status.IsEnabled.Should().BeTrue();
        result.Status.ActiveSessionStartedAtUtc.Should()
            .Be(ProtectionHarness.Start.UtcDateTime.AddMinutes(10));
        result.Warnings.Should().ContainSingle().Which.Should().Be("Block page port is busy.");

        harness.Engine.LastReconcileActive.Should().BeTrue();
        harness.Sessions.Sessions.Should().HaveCount(2);
        var recovered = harness.Sessions.Active;
        recovered.Should().NotBeNull();
        recovered!.Trigger.Should().Be(SessionTrigger.Recovery);

        harness.Audits.Entries.Select(x => x.EventType).Should().Equal(
            AuditEventType.SessionInterrupted,
            AuditEventType.SessionRecovered);
    }

    [Fact]
    public async Task Reconcile_closes_open_attention_events_at_the_last_heartbeat()
    {
        var harness = new ProtectionHarness();
        harness.SettingsRow.EnableProtection(ProtectionHarness.Start.UtcDateTime);
        var stale = StudySession.Start(
            ProtectionHarness.Start.UtcDateTime,
            new DateOnly(2026, 10, 29),
            SessionTrigger.Manual,
            monitoringEnabled: true);
        stale.Heartbeat(ProtectionHarness.Start.UtcDateTime.AddMinutes(5));
        harness.Sessions.Sessions.Add(stale);

        var open = AttentionEvent.Open(
            stale.Id,
            AttentionState.Focused,
            ProtectionHarness.Start.UtcDateTime);
        harness.AttentionEvents.Events.Add(open);
        harness.Clock.Advance(TimeSpan.FromMinutes(10));

        await harness.Service.ReconcileAsync();

        harness.AttentionEvents.CloseOpenCalls.Should().ContainSingle().Which
            .Should().Be(ProtectionHarness.Start.UtcDateTime.AddMinutes(5));
        open.IsOpen.Should().BeFalse();
        open.EndedAtUtc.Should().Be(ProtectionHarness.Start.UtcDateTime.AddMinutes(5));
        open.DurationSeconds.Should().Be(300);
    }

    [Fact]
    public async Task Reconcile_warns_when_open_attention_events_cannot_be_closed()
    {
        var harness = new ProtectionHarness();
        harness.SettingsRow.EnableProtection(ProtectionHarness.Start.UtcDateTime);
        var stale = StudySession.Start(
            ProtectionHarness.Start.UtcDateTime,
            new DateOnly(2026, 10, 29),
            SessionTrigger.Manual,
            monitoringEnabled: true);
        harness.Sessions.Sessions.Add(stale);
        harness.AttentionEvents.Events.Add(
            AttentionEvent.Open(stale.Id, AttentionState.Focused, ProtectionHarness.Start.UtcDateTime));
        harness.AttentionEvents.ThrowOnCloseOpen = true;

        var result = await harness.Service.ReconcileAsync();

        result.Changed.Should().BeTrue();
        result.Warnings.Should().Contain("Không thể đóng attention event còn mở của phiên bị gián đoạn.");
        harness.Sessions.Active.Should().NotBeNull();
    }

    [Fact]
    public async Task Reconcile_with_protection_off_cleans_resources_and_has_no_session()
    {
        var harness = new ProtectionHarness();

        var result = await harness.Service.ReconcileAsync();

        result.Changed.Should().BeFalse();
        result.Status.IsEnabled.Should().BeFalse();
        harness.Engine.ReconcileCount.Should().Be(1);
        harness.Engine.LastReconcileActive.Should().BeFalse();
        harness.Sessions.Sessions.Should().BeEmpty();
        harness.Audits.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task Reconcile_engine_failure_marks_status_degraded_audits_and_does_not_create_fake_session()
    {
        var harness = new ProtectionHarness();
        harness.SettingsRow.EnableProtection(ProtectionHarness.Start.UtcDateTime);
        harness.Engine.ThrowOnReconcile = true;

        var result = await harness.Service.ReconcileAsync();

        result.Status.IsEnabled.Should().BeTrue();
        result.Status.IsDegraded.Should().BeTrue();
        result.Status.DegradedReason.Should().NotBeNullOrWhiteSpace();
        result.Warnings.Should().ContainSingle();
        harness.SettingsRow.ProtectionEnabled.Should().BeTrue();
        harness.Sessions.Active.Should().BeNull();
        harness.Audits.Entries.Should().ContainSingle(x =>
            x.EventType == AuditEventType.ProtectionDegraded && x.Actor == AuditActor.System);

        // Once the underlying engine issue resolves, a retry reconcile restores protection and starts the recovery session.
        harness.Engine.ThrowOnReconcile = false;
        var retry = await harness.Service.ReconcileAsync();

        retry.Changed.Should().BeTrue();
        retry.Status.IsEnabled.Should().BeTrue();
        retry.Status.IsDegraded.Should().BeFalse();
        harness.Sessions.Active.Should().NotBeNull();
        harness.Sessions.Active!.Trigger.Should().Be(SessionTrigger.Recovery);
        harness.Audits.Entries.Should().Contain(x => x.EventType == AuditEventType.SessionRecovered);
    }

    [Fact]
    public async Task Enable_repairs_inactive_engine_even_when_settings_already_show_protection_enabled()
    {
        var harness = new ProtectionHarness();
        harness.SettingsRow.EnableProtection(ProtectionHarness.Start.UtcDateTime);
        harness.Engine.ThrowOnReconcile = true;
        await harness.Service.ReconcileAsync();

        var degradedStatus = await harness.Service.GetStatusAsync();
        degradedStatus.IsEnabled.Should().BeTrue();
        degradedStatus.IsDegraded.Should().BeTrue();

        // Parent triggers EnableAsync to repair the broken engine.
        harness.Engine.ThrowOnReconcile = false;
        harness.Session.Authenticate();
        var repaired = await harness.Service.EnableAsync();

        repaired.Changed.Should().BeTrue();
        repaired.Status.IsEnabled.Should().BeTrue();
        repaired.Status.IsDegraded.Should().BeFalse();
        harness.Engine.ApplyCount.Should().Be(1);
        harness.Sessions.Active.Should().NotBeNull();
    }

    [Fact]
    public async Task GetStatus_reports_the_active_session()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();

        var status = await harness.Service.GetStatusAsync();

        status.IsEnabled.Should().BeTrue();
        status.ActiveSessionStartedAtUtc.Should().Be(ProtectionHarness.Start.UtcDateTime);
        status.MonitoringEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task Schedule_enable_requires_the_schedule_to_be_on()
    {
        var harness = new ProtectionHarness();

        var result = await harness.Service.EnableForScheduleAsync();

        result.Changed.Should().BeFalse();
        harness.SettingsRow.ProtectionEnabled.Should().BeFalse();
        harness.Engine.ApplyCount.Should().Be(0);
        harness.Sessions.Sessions.Should().BeEmpty();
    }

    [Fact]
    public async Task Schedule_enable_starts_a_schedule_session_as_the_system()
    {
        var harness = new ProtectionHarness();
        harness.SettingsRow.SetScheduleEnabled(true, ProtectionHarness.Start.UtcDateTime);

        var result = await harness.Service.EnableForScheduleAsync();

        result.Changed.Should().BeTrue();
        result.Status.IsEnabled.Should().BeTrue();
        harness.SettingsRow.ProtectionSource.Should().Be(ProtectionSource.Schedule);
        harness.Sessions.Active!.Trigger.Should().Be(SessionTrigger.Schedule);
        harness.Audits.Entries.Should().ContainSingle(x =>
            x.EventType == AuditEventType.ProtectionOn && x.Actor == AuditActor.System);
    }

    [Fact]
    public async Task Schedule_disable_leaves_manually_enabled_protection_on()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();

        var result = await harness.Service.DisableForScheduleAsync();

        result.Changed.Should().BeFalse();
        harness.SettingsRow.ProtectionEnabled.Should().BeTrue();
        harness.SettingsRow.ProtectionSource.Should().Be(ProtectionSource.Manual);
        harness.Engine.RemoveCount.Should().Be(0);
        harness.Sessions.Active.Should().NotBeNull();
    }

    [Fact]
    public async Task Manual_disable_inside_an_active_window_sets_an_override()
    {
        var harness = new ProtectionHarness();
        harness.SettingsRow.SetScheduleEnabled(true, ProtectionHarness.Start.UtcDateTime);
        harness.ScheduleWindows.Windows.Add(
            ScheduleWindow.Create(ScheduleDays.Thursday, 480, 540, "Giờ học", ProtectionHarness.Start.UtcDateTime));
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();

        var result = await harness.Service.DisableAsync();

        result.Status.IsEnabled.Should().BeFalse();
        harness.SettingsRow.ProtectionEnabled.Should().BeFalse();
        harness.SettingsRow.ScheduleOverrideUntilUtc.Should()
            .Be(ProtectionHarness.Start.UtcDateTime.AddHours(1));

        var description = harness.Audits.Entries
            .Single(x => x.EventType == AuditEventType.ProtectionOff)
            .Description;
        description.Should().Contain("override");
    }

    [Fact]
    public async Task Manual_disable_outside_a_window_does_not_create_an_override()
    {
        var harness = new ProtectionHarness();
        harness.SettingsRow.SetScheduleEnabled(true, ProtectionHarness.Start.UtcDateTime);
        harness.ScheduleWindows.Windows.Add(
            ScheduleWindow.Create(ScheduleDays.Thursday, 600, 660, "Muộn hơn", ProtectionHarness.Start.UtcDateTime));
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();

        await harness.Service.DisableAsync();

        harness.SettingsRow.ScheduleOverrideUntilUtc.Should().BeNull();
    }

    [Fact]
    public async Task Exit_disable_requires_an_authenticated_parent()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();
        harness.Session.Lock();

        var act = () => harness.Service.DisableForExitAsync();

        await act.Should().ThrowAsync<ParentAuthorizationException>();
        harness.SettingsRow.ProtectionEnabled.Should().BeTrue();
        harness.Sessions.Active.Should().NotBeNull();
        harness.Engine.RemoveCount.Should().Be(0);
    }

    [Fact]
    public async Task Exit_disable_inside_an_active_window_does_not_create_an_override()
    {
        var harness = new ProtectionHarness();
        harness.SettingsRow.SetScheduleEnabled(true, ProtectionHarness.Start.UtcDateTime);
        harness.ScheduleWindows.Windows.Add(
            ScheduleWindow.Create(ScheduleDays.Thursday, 480, 540, "Giờ học", ProtectionHarness.Start.UtcDateTime));
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();

        var result = await harness.Service.DisableForExitAsync();

        result.Status.IsEnabled.Should().BeFalse();
        harness.SettingsRow.ProtectionEnabled.Should().BeFalse();
        harness.SettingsRow.ScheduleOverrideUntilUtc.Should().BeNull();
        harness.Sessions.Active.Should().BeNull();
    }

    [Fact]
    public async Task Enabling_starts_the_heartbeat_for_the_new_session()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();

        await harness.Service.EnableAsync();

        var session = harness.Sessions.Active;
        session.Should().NotBeNull();
        harness.Heartbeat.StartedSessions.Should().ContainSingle().Which.Should().Be(session!.Id);
        harness.Heartbeat.IsRunning.Should().BeTrue();
        harness.Heartbeat.StopCount.Should().Be(0);
        harness.Activity.Started.Should().ContainSingle().Which.Should().Be(session.Id);
        harness.Activity.IsRunning.Should().BeTrue();
        harness.Activity.StopCalls.Should().Be(0);
    }

    [Fact]
    public async Task Activity_start_failure_does_not_block_protection()
    {
        var harness = new ProtectionHarness();
        harness.Activity.ThrowOnStart = true;
        harness.Session.Authenticate();

        var result = await harness.Service.EnableAsync();

        result.Changed.Should().BeTrue();
        harness.SettingsRow.ProtectionEnabled.Should().BeTrue();
        harness.Sessions.Active.Should().NotBeNull();
        harness.Heartbeat.IsRunning.Should().BeTrue();
        harness.Logger.Errors.Should().Contain(error =>
            error.Contains("Could not start activity sampling"));
    }

    [Fact]
    public async Task Enabling_starts_attention_monitoring_for_the_new_session()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();

        await harness.Service.EnableAsync();

        var session = harness.Sessions.Active;
        session.Should().NotBeNull();
        session!.MonitoringEnabled.Should().BeTrue();
        harness.AttentionMonitor.Started.Should().ContainSingle().Which.Should().Be(session.Id);
        harness.AttentionMonitor.IsRunning.Should().BeTrue();
        harness.AttentionPipeline.StartCalls.Should().Be(1);
        harness.AttentionPipeline.IsRunning.Should().BeTrue();
        harness.AttentionMonitor.StopCalls.Should().Be(0);
        harness.AttentionPipeline.StopCalls.Should().Be(0);
    }

    [Fact]
    public async Task Monitoring_disabled_does_not_start_the_camera()
    {
        var harness = new ProtectionHarness();
        harness.SettingsRow.UpdateMonitoring(
            monitoringEnabled: false,
            monitorOnlyDuringClasses: false,
            ProtectionHarness.Start.UtcDateTime);
        harness.Session.Authenticate();

        await harness.Service.EnableAsync();

        harness.Sessions.Active!.MonitoringEnabled.Should().BeFalse();
        harness.AttentionMonitor.Started.Should().BeEmpty();
        harness.AttentionMonitor.IsRunning.Should().BeFalse();
        harness.AttentionPipeline.StartCalls.Should().Be(0);
        harness.AttentionPipeline.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task Attention_start_failure_does_not_block_protection()
    {
        var harness = new ProtectionHarness();
        harness.AttentionMonitor.ThrowOnStart = true;
        harness.Session.Authenticate();

        var result = await harness.Service.EnableAsync();

        result.Changed.Should().BeTrue();
        harness.SettingsRow.ProtectionEnabled.Should().BeTrue();
        harness.Sessions.Active.Should().NotBeNull();
        harness.Heartbeat.IsRunning.Should().BeTrue();
        harness.Activity.IsRunning.Should().BeTrue();
        harness.AttentionPipeline.StartCalls.Should().Be(0);
        harness.Logger.Errors.Should().Contain(error =>
            error.Contains("Could not start attention monitoring"));
    }

    [Fact]
    public async Task Pipeline_start_failure_stops_the_monitor_and_keeps_protection_on()
    {
        var harness = new ProtectionHarness();
        harness.AttentionPipeline.ThrowOnStart = true;
        harness.Session.Authenticate();

        await harness.Service.EnableAsync();

        harness.SettingsRow.ProtectionEnabled.Should().BeTrue();
        harness.Sessions.Active.Should().NotBeNull();
        harness.AttentionMonitor.IsRunning.Should().BeFalse();
        harness.AttentionMonitor.StopCalls.Should().Be(1);
        harness.AttentionPipeline.IsRunning.Should().BeFalse();
        harness.Logger.Errors.Should().Contain(error =>
            error.Contains("Could not start attention monitoring"));
    }

    [Fact]
    public async Task Disabling_stops_attention_before_completing_the_session()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();
        harness.Session.Authenticate();

        await harness.Service.DisableAsync();

        harness.AttentionPipeline.StopCalls.Should().Be(1);
        harness.AttentionPipeline.IsRunning.Should().BeFalse();
        harness.AttentionMonitor.StopCalls.Should().Be(1);
        harness.AttentionMonitor.IsRunning.Should().BeFalse();
        harness.Sessions.Active.Should().BeNull();
    }

    [Fact]
    public async Task Attention_stop_failure_does_not_block_disabling()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();
        harness.AttentionMonitor.ThrowOnStop = true;
        harness.Session.Authenticate();

        await harness.Service.DisableAsync();

        harness.SettingsRow.ProtectionEnabled.Should().BeFalse();
        harness.Sessions.Active.Should().BeNull();
        harness.AttentionPipeline.StopCalls.Should().Be(1);
        harness.Logger.Errors.Should().Contain(error =>
            error.Contains("Could not stop attention monitoring"));
    }

    [Fact]
    public async Task Disabling_stops_the_heartbeat_before_completing_the_session()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();
        harness.Clock.Advance(TimeSpan.FromMinutes(5));
        harness.Session.Authenticate();

        await harness.Service.DisableAsync();

        harness.Heartbeat.StopCount.Should().Be(1);
        harness.Heartbeat.IsRunning.Should().BeFalse();
        harness.Activity.StopCalls.Should().Be(1);
        harness.Activity.IsRunning.Should().BeFalse();
        harness.Sessions.Active.Should().BeNull();
        harness.Sessions.Sessions.Should().ContainSingle()
            .Which.Status.Should().Be(StudySessionStatus.Completed);
    }

    [Fact]
    public async Task Engine_remove_failure_restarts_the_heartbeat()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();
        harness.Engine.ThrowOnRemove = true;

        var act = () => harness.Service.DisableAsync();

        await act.Should().ThrowAsync<ProtectionEngineException>();
        harness.Sessions.Active.Should().NotBeNull();
        harness.Heartbeat.StopCount.Should().Be(1);
        harness.Heartbeat.StartedSessions.Should().HaveCount(2);
        harness.Heartbeat.IsRunning.Should().BeTrue();
        harness.Activity.StopCalls.Should().Be(1);
        harness.Activity.Started.Should().HaveCount(2);
        harness.Activity.IsRunning.Should().BeTrue();
        harness.AttentionMonitor.StopCalls.Should().Be(1);
        harness.AttentionMonitor.Started.Should().HaveCount(2);
        harness.AttentionMonitor.IsRunning.Should().BeTrue();
        harness.AttentionPipeline.IsRunning.Should().BeTrue();
    }

    [Fact]
    public async Task Reconcile_starts_the_heartbeat_for_the_recovery_session()
    {
        var harness = new ProtectionHarness();
        harness.SettingsRow.EnableProtection(ProtectionHarness.Start.UtcDateTime);
        harness.Sessions.Sessions.Add(StudySession.Start(
            ProtectionHarness.Start.UtcDateTime,
            new DateOnly(2026, 10, 29),
            SessionTrigger.Manual,
            monitoringEnabled: true));
        harness.Clock.Advance(TimeSpan.FromMinutes(10));

        await harness.Service.ReconcileAsync();

        var recovered = harness.Sessions.Active;
        recovered.Should().NotBeNull();
        recovered!.Trigger.Should().Be(SessionTrigger.Recovery);
        harness.Heartbeat.StartedSessions.Should().ContainSingle().Which.Should().Be(recovered.Id);
        harness.Heartbeat.IsRunning.Should().BeTrue();
        harness.Heartbeat.StopCount.Should().Be(1);
        harness.Activity.Started.Should().ContainSingle().Which.Should().Be(recovered.Id);
        harness.Activity.IsRunning.Should().BeTrue();
        harness.Activity.StopCalls.Should().Be(1);
        harness.AttentionMonitor.StopCalls.Should().Be(1);
        harness.AttentionMonitor.Started.Should().ContainSingle().Which.Should().Be(recovered.Id);
        harness.AttentionMonitor.IsRunning.Should().BeTrue();
        harness.AttentionPipeline.StartCalls.Should().Be(1);
        harness.AttentionPipeline.IsRunning.Should().BeTrue();
    }

    [Fact]
    public async Task Reconcile_with_protection_off_does_not_start_the_camera()
    {
        var harness = new ProtectionHarness();

        await harness.Service.ReconcileAsync();

        harness.AttentionMonitor.Started.Should().BeEmpty();
        harness.AttentionMonitor.IsRunning.Should().BeFalse();
        harness.AttentionMonitor.StopCalls.Should().Be(1);
        harness.AttentionPipeline.StartCalls.Should().Be(0);
        harness.AttentionPipeline.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task Reconcile_with_protection_off_does_not_start_the_heartbeat()
    {
        var harness = new ProtectionHarness();

        await harness.Service.ReconcileAsync();

        harness.Heartbeat.StartedSessions.Should().BeEmpty();
        harness.Heartbeat.IsRunning.Should().BeFalse();
        harness.Heartbeat.StopCount.Should().Be(1);
        harness.Activity.Started.Should().BeEmpty();
        harness.Activity.IsRunning.Should().BeFalse();
        harness.Activity.StopCalls.Should().Be(1);
    }

    [Fact]
    public async Task Recovery_keeps_the_old_session_untouched_and_adds_no_downtime()
    {
        var harness = new ProtectionHarness();
        harness.SettingsRow.EnableProtection(ProtectionHarness.Start.UtcDateTime);
        var stale = StudySession.Start(
            ProtectionHarness.Start.UtcDateTime,
            new DateOnly(2026, 10, 29),
            SessionTrigger.Manual,
            monitoringEnabled: true);
        stale.AddActiveSeconds(30, ProtectionHarness.Start.UtcDateTime);
        harness.Sessions.Sessions.Add(stale);
        harness.Clock.Advance(TimeSpan.FromHours(1));

        await harness.Service.ReconcileAsync();

        stale.Status.Should().Be(StudySessionStatus.Interrupted);
        stale.ActiveSeconds.Should().Be(30);
        stale.EndedAtUtc.Should().Be(ProtectionHarness.Start.UtcDateTime);
        stale.StartedAtUtc.Should().Be(ProtectionHarness.Start.UtcDateTime);

        var recovered = harness.Sessions.Active;
        recovered.Should().NotBeNull();
        recovered!.Id.Should().NotBe(stale.Id);
        recovered.ActiveSeconds.Should().Be(0);
        recovered.LastHeartbeatAtUtc.Should()
            .Be(ProtectionHarness.Start.UtcDateTime.AddHours(1));
    }

    [Fact]
    public async Task Concurrent_enables_create_one_session_and_start_one_heartbeat()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Engine.ApplyGate = gate;

        var first = harness.Service.EnableAsync();
        await WaitUntilAsync(() => harness.Engine.ApplyCount == 1);
        var second = harness.Service.EnableAsync();

        gate.SetResult();
        var results = await Task.WhenAll(first, second);

        results[0].Changed.Should().BeTrue();
        results[1].Changed.Should().BeFalse();
        harness.Sessions.Sessions.Should().ContainSingle();
        harness.Sessions.Active.Should().NotBeNull();
        harness.Heartbeat.StartedSessions.Should().ContainSingle();
        harness.Activity.Started.Should().ContainSingle();
        harness.Engine.ApplyCount.Should().Be(1);
        harness.Settings.UpdateCount.Should().Be(1);
    }

    [Fact]
    public async Task Repeated_enable_disable_cycles_start_and_stop_the_heartbeat()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();

        await harness.Service.EnableAsync();
        await harness.Service.DisableAsync();
        await harness.Service.EnableAsync();
        await harness.Service.DisableAsync();

        harness.Sessions.Sessions.Should().HaveCount(2)
            .And.OnlyContain(session => session.Status == StudySessionStatus.Completed);
        harness.Heartbeat.StartedSessions.Should().HaveCount(2);
        harness.Heartbeat.StopCount.Should().Be(2);
        harness.Heartbeat.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task Heartbeat_start_failure_rolls_back_the_session_and_engine()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        harness.Heartbeat.ThrowOnStart = true;

        var act = () => harness.Service.EnableAsync();

        await act.Should().ThrowAsync<InvalidOperationException>();
        harness.SettingsRow.ProtectionEnabled.Should().BeFalse();
        harness.Engine.RemoveCount.Should().Be(1);
        harness.Heartbeat.StopCount.Should().Be(1);
        harness.Sessions.Active.Should().BeNull();
        harness.Sessions.Sessions.Should().ContainSingle()
            .Which.Status.Should().Be(StudySessionStatus.Aborted);
    }

    [Fact]
    public async Task Disable_rollback_reapply_failure_surfaces_degraded_status_for_partially_active_engine()
    {
        var harness = new ProtectionHarness();
        harness.Session.Authenticate();
        await harness.Service.EnableAsync();

        harness.Engine.ThrowOnRemove = true;
        harness.Engine.LeavePartiallyActiveOnRemoveFailure = true;
        harness.Engine.ThrowOnApply = true;

        var act = () => harness.Service.DisableAsync();
        await act.Should().ThrowAsync<EduFocus.Ports.Protection.ProtectionEngineException>();

        // Rollback attempted to re-apply the partially torn-down engine, and because re-apply
        // failed, ProtectionStatus must report IsDegraded = true rather than hiding the failure (#176).
        harness.Engine.ApplyCount.Should().Be(2);
        var status = await harness.Service.GetStatusAsync();
        status.IsEnabled.Should().BeTrue();
        status.IsDegraded.Should().BeTrue();
        status.DegradedReason.Should().NotBeNullOrWhiteSpace();
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);

        while (DateTime.UtcNow < deadline)
        {
            if (condition())
                return;

            await Task.Delay(10);
        }

        throw new TimeoutException("Condition was not met in time.");
    }
}
