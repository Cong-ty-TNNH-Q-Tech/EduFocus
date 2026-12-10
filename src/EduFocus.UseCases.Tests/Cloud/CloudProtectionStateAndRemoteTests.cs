using System.Text.Json;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.UseCases.Cloud;
using EduFocus.UseCases.Tests.TestSupport;
using FluentAssertions;

namespace EduFocus.UseCases.Tests.Cloud;

public sealed class CloudProtectionStateAndRemoteTests
{
    private static readonly Guid CommandId = Guid.Parse("aaaa1111-2222-3333-4444-555555555555");
    private static readonly Guid MobileDeviceId = Guid.Parse("bbbb1111-2222-3333-4444-555555555555");

    [Fact]
    public async Task Remote_command_scope_authorizes_enable_without_unlocking_parent_mode()
    {
        var harness = new ProtectionHarness();
        harness.Session.IsAuthenticated.Should().BeFalse();

        using (harness.Session.BeginRemoteCommand(CommandId, MobileDeviceId))
        {
            harness.Session.IsAuthenticated.Should().BeFalse();
            harness.Session.CurrentRemoteCommand.Should().NotBeNull();

            var result = await harness.Service.EnableAsync();

            result.Changed.Should().BeTrue();
            result.Status.IsEnabled.Should().BeTrue();
        }

        harness.Session.CurrentRemoteCommand.Should().BeNull();
        harness.Session.IsAuthenticated.Should().BeFalse();
        harness.SettingsRow.ProtectionEnabled.Should().BeTrue();
        harness.SettingsRow.ProtectionSource.Should().Be(ProtectionSource.Remote);

        var remoteAudit = harness.Audits.Entries
            .Should()
            .Contain(entry => entry.EventType == AuditEventType.RemoteProtectionCommand)
            .Subject;
        remoteAudit.Actor.Should().Be(AuditActor.Parent);
        using var json = JsonDocument.Parse(remoteAudit.MetadataJson!);
        json.RootElement.GetProperty("commandId").GetString().Should().Be(CommandId.ToString("D"));
        json.RootElement.GetProperty("requestedByDeviceId").GetString().Should().Be(MobileDeviceId.ToString("D"));
        json.RootElement.GetProperty("action").GetString().Should().Be("enable_protection");
        json.RootElement.GetProperty("changed").GetBoolean().Should().BeTrue();
        json.RootElement.GetProperty("source").GetString().Should().Be("remote");
    }

    [Fact]
    public async Task Remote_disable_during_active_schedule_window_creates_override_until_window_end()
    {
        var harness = new ProtectionHarness();
        harness.SettingsRow.SetScheduleEnabled(true, ProtectionHarness.Start.UtcDateTime);

        var window = ScheduleWindow.Create(
            ScheduleDays.All,
            startMinutes: 7 * 60 + 30,
            endMinutes: 10 * 60,
            label: "Morning",
            nowUtc: ProtectionHarness.Start.UtcDateTime);
        await harness.ScheduleWindows.AddAsync(window);

        await harness.Service.EnableForScheduleAsync();
        harness.SettingsRow.ProtectionEnabled.Should().BeTrue();
        harness.SettingsRow.ProtectionSource.Should().Be(ProtectionSource.Schedule);

        using (harness.Session.BeginRemoteCommand(CommandId, MobileDeviceId))
        {
            var disableResult = await harness.Service.DisableAsync();
            disableResult.Changed.Should().BeTrue();
            disableResult.Status.IsEnabled.Should().BeFalse();
        }

        var expectedOverrideEnd = new DateTime(2026, 10, 29, 10, 0, 0, DateTimeKind.Utc);
        harness.SettingsRow.ScheduleOverrideUntilUtc.Should().Be(expectedOverrideEnd);

        // Next schedule tick during the overridden window must NOT re-enable protection.
        var reconcile = await harness.Service.ReconcileAsync();
        reconcile.Status.IsEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Decorator_emits_protection_state_and_remote_protection_off_events()
    {
        var harness = new ProtectionHarness();
        var sink = new RecordingCloudEventSink();
        var dailySummaryProducer = new CloudDailySummaryProducer(
            harness.Sessions,
            sink,
            harness.Logger,
            harness.Clock);
        var stateProducer = new CloudProtectionStateProducer(
            harness.Settings,
            sink,
            harness.Logger,
            harness.Clock);
        var decorator = new CloudEventProtectionDecorator(
            harness.Service,
            dailySummaryProducer,
            sink,
            harness.Logger,
            harness.Clock,
            reports: null,
            sessions: harness.Sessions,
            protectionStates: stateProducer,
            authorizer: harness.Session);

        using (harness.Session.BeginRemoteCommand(CommandId, MobileDeviceId))
        {
            await decorator.EnableAsync();
        }

        sink.Enqueued.Should().ContainSingle(e => e.Type == "protection_state");
        var enablePayload = sink.Enqueued.Single(e => e.Type == "protection_state").Payload;
        enablePayload.GetProperty("enabled").GetBoolean().Should().BeTrue();
        enablePayload.GetProperty("source").GetString().Should().Be("remote");

        sink.Enqueued.Clear();
        harness.Clock.Advance(TimeSpan.FromMinutes(15));

        using (harness.Session.BeginRemoteCommand(Guid.NewGuid(), MobileDeviceId))
        {
            await decorator.DisableAsync();
        }

        var offEvent = sink.Enqueued.Should().ContainSingle(e => e.Type == "protection_off").Subject;
        offEvent.Payload.GetProperty("source").GetString().Should().Be("remote");

        var disableStateEvent = sink.Enqueued.Should().ContainSingle(e => e.Type == "protection_state").Subject;
        disableStateEvent.Payload.GetProperty("enabled").GetBoolean().Should().BeFalse();
        disableStateEvent.Payload.GetProperty("source").GetString().Should().Be("remote");
    }
}
