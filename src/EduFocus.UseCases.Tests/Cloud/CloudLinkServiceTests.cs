using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.Privacy;
using EduFocus.Ports.Outbound.Cloud;
using EduFocus.Ports.Security;
using EduFocus.UseCases.Tests.TestSupport;
using FluentAssertions;

namespace EduFocus.UseCases.Tests.Cloud;

public sealed class CloudLinkServiceTests
{
    [Fact]
    public async Task Status_is_local_and_mutations_require_parent_mode()
    {
        var harness = CloudLinkHarness.Create(authenticated: false);

        var snapshot = await harness.Service.GetStatusAsync();

        snapshot.IsEnabled.Should().BeFalse();
        snapshot.HasConsent.Should().BeFalse();

        var consent = () => harness.Service.AcceptConsentAsync();
        await consent.Should().ThrowAsync<ParentAuthorizationException>();

        var enable = EnableAsync(harness.Service);
        await enable.Should().ThrowAsync<ParentAuthorizationException>();

        harness.Sync.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Enable_without_consent_is_rejected_and_makes_no_network_call()
    {
        var harness = CloudLinkHarness.Create();

        var enable = EnableAsync(harness.Service);

        await enable.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*đồng ý*");
        harness.Sync.Calls.Should().BeEmpty();
        harness.Links.Stored.Should().BeNull();
    }

    [Fact]
    public async Task Enable_rejects_an_http_url_for_a_public_host()
    {
        var harness = CloudLinkHarness.Create();
        await harness.AcceptConsentAsync();

        var enable = EnableAsync(harness.Service, "http://cloud.example.com");

        await enable.Should().ThrowAsync<ArgumentException>();
        harness.Sync.Calls.Should().BeEmpty();
        harness.Links.Stored!.IsEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Enable_creates_a_pairing_code_and_keeps_the_token_out_of_audits_and_status()
    {
        var harness = CloudLinkHarness.Create();
        await harness.AcceptConsentAsync();

        var info = await harness.Service.EnableAsync(CloudLinkHarness.Options());

        info.SessionId.Should().Be(FakeCloudSyncPort.SessionId);
        info.Code.Should().Be(FakeCloudSyncPort.PairingCode);
        info.QrPayload.Should().StartWith("edufocus://pair?v=1&");
        info.ExpiresAtUtc.Should().Be(new DateTime(2026, 11, 17, 9, 10, 0, DateTimeKind.Utc));

        harness.Sync.CreateRequests.Should().ContainSingle()
            .Which.TimeZoneId.Should().Be("Asia/Ho_Chi_Minh");
        harness.Sync.CreateRequests[0].DesktopName.Should().Be("PC của An");

        var link = harness.Links.Stored!;
        link.IsEnabled.Should().BeTrue();
        link.HasConsent.Should().BeTrue();
        link.ConsentVersion.Should().Be("3.0").And.Be(PrivacyNoticeVersion.Current);
        link.DesktopToken.Should().Be(FakeCloudSyncPort.DesktopToken);
        link.HasActivePairing(CloudLinkHarness.Start.UtcDateTime).Should().BeTrue();

        harness.Audits.Entries.Select(entry => entry.EventType)
            .Should().BeEquivalentTo(
                [AuditEventType.CloudConsentRecorded, AuditEventType.CloudPairingCodeCreated]);
        harness.Audits.Entries
            .Single(entry => entry.EventType == AuditEventType.CloudConsentRecorded)
            .MetadataJson.Should().Contain("\"version\":\"3.0\"");

        var auditText = string.Join(
            "\n",
            harness.Audits.Entries.Select(entry => $"{entry.Description}\n{entry.MetadataJson}"));
        auditText.Should().NotContain(FakeCloudSyncPort.DesktopToken);
        auditText.Should().NotContain(FakeCloudSyncPort.PairingCode);

        var logText = string.Join("\n", harness.Logger.Warnings.Concat(harness.Logger.Errors));
        logText.Should().NotContain(FakeCloudSyncPort.DesktopToken);

        var snapshot = await harness.Service.GetStatusAsync();
        snapshot.ActivePairing.Should().NotBeNull();
        snapshot.ActivePairing!.Code.Should().Be(FakeCloudSyncPort.PairingCode);
        snapshot.ToString().Should().NotContain(FakeCloudSyncPort.DesktopToken);
    }

    [Fact]
    public async Task Enable_rejects_a_second_pairing_session_while_the_first_is_active()
    {
        var harness = CloudLinkHarness.Create();
        await harness.AcceptConsentAsync();
        await harness.EnableAsync();

        var enable = EnableAsync(harness.Service);

        await enable.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*phiên ghép nối*");
        harness.Sync.Calls.Count(call => call == "create-pairing").Should().Be(1);
    }

    [Fact]
    public async Task Status_does_not_touch_the_network_while_the_cloud_is_disabled()
    {
        var harness = CloudLinkHarness.Create();
        await harness.AcceptConsentAsync();

        var snapshot = await harness.Service.GetStatusAsync();

        snapshot.IsEnabled.Should().BeFalse();
        snapshot.HasConsent.Should().BeTrue();
        snapshot.RemoteStatusChecked.Should().BeFalse();
        harness.Sync.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Status_completes_the_link_when_the_phone_claims_the_code()
    {
        var harness = CloudLinkHarness.Create();
        await harness.AcceptConsentAsync();
        await harness.EnableAsync();

        harness.Sync.PairingStatus = FakeCloudSyncPort.CreateClaimedStatus();
        harness.Sync.RemoteStatus = FakeCloudSyncPort.CreateRemoteStatus();

        var snapshot = await harness.Service.GetStatusAsync();

        snapshot.IsEnabled.Should().BeTrue();
        snapshot.IsLinked.Should().BeTrue();
        snapshot.FamilyId.Should().Be(FakeCloudSyncPort.FamilyId);
        snapshot.DesktopDeviceId.Should().Be(FakeCloudSyncPort.DesktopDeviceId);
        snapshot.LinkedAtUtc.Should().Be(new DateTime(2026, 11, 17, 9, 0, 20, DateTimeKind.Utc));
        snapshot.LastSyncAtUtc.Should().Be(new DateTime(2026, 11, 17, 9, 0, 30, DateTimeKind.Utc));
        snapshot.Devices.Should().HaveCount(2);
        snapshot.PendingSyncEvents.Should().Be(2);
        snapshot.ActivePairing.Should().BeNull();
        snapshot.ToString().Should().NotContain(FakeCloudSyncPort.DesktopToken);
        snapshot.HasActivitySharingConsent.Should().BeTrue();
        snapshot.ActivitySharingConsentAtUtc.Should().Be(new DateTime(2026, 11, 17, 9, 0, 20, DateTimeKind.Utc));
        snapshot.ConsentVersion.Should().Be("3.0");
        snapshot.ActivitySharingConsentVersion.Should().Be("3.0");

        harness.Audits.Entries.Should().Contain(
            entry => entry.EventType == AuditEventType.CloudLinkEnabled
                && entry.MetadataJson != null
                && entry.MetadataJson.Contains("\"consentVersion\":\"3.0\"")
                && entry.MetadataJson.Contains("\"activitySharingConsentVersion\":\"3.0\""));

        var link = harness.Links.Stored!;
        link.DesktopToken.Should().Be(FakeCloudSyncPort.DesktopToken);
        link.PairingSessionId.Should().BeNull();
        link.PairingCode.Should().BeNull();
    }

    [Fact]
    public async Task Status_disables_the_link_when_the_pairing_code_expires()
    {
        var harness = CloudLinkHarness.Create();
        await harness.AcceptConsentAsync();
        await harness.EnableAsync();

        QueueEvent(harness);
        harness.Clock.Advance(TimeSpan.FromMinutes(11));
        harness.Sync.PairingStatus = FakeCloudSyncPort.CreatePendingStatus()
            with { Status = CloudPairingStatus.Expired };

        var snapshot = await harness.Service.GetStatusAsync();

        snapshot.IsEnabled.Should().BeFalse();
        snapshot.IsLinked.Should().BeFalse();
        harness.Links.Stored!.DesktopToken.Should().BeNull();
        harness.Links.Stored.HasConsent.Should().BeTrue();
        harness.Outbox.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Status_reports_a_safe_error_when_the_cloud_is_unreachable()
    {
        var harness = CloudLinkHarness.Create();
        await harness.SeedLinkedAsync();

        harness.Sync.LinkStatusFailure = new CloudSyncException(
            CloudErrorCodes.Network,
            "Không kết nối được tới máy chủ cloud.",
            isNetworkError: true);

        var snapshot = await harness.Service.GetStatusAsync();

        snapshot.IsEnabled.Should().BeTrue();
        snapshot.IsLinked.Should().BeTrue();
        snapshot.RemoteStatusChecked.Should().BeFalse();
        snapshot.LastError.Should().Be("Không kết nối được tới máy chủ cloud.");
        harness.Logger.Warnings.Should().Contain(message => message.Contains(CloudErrorCodes.Network));
        string.Join("\n", harness.Logger.Warnings)
            .Should().NotContain(FakeCloudSyncPort.DesktopToken);
    }

    [Fact]
    public async Task Status_clears_the_local_link_when_the_server_rejects_the_token()
    {
        var harness = CloudLinkHarness.Create();
        await harness.SeedLinkedAsync();
        QueueEvent(harness);

        harness.Sync.LinkStatusFailure = new CloudSyncException(
            CloudErrorCodes.Unauthorized,
            "Máy chủ cloud từ chối token của thiết bị này.",
            statusCode: 401);

        var snapshot = await harness.Service.GetStatusAsync();

        snapshot.IsEnabled.Should().BeFalse();
        snapshot.IsLinked.Should().BeFalse();
        snapshot.LastError.Should().NotBeNullOrWhiteSpace();
        harness.Outbox.Items.Should().BeEmpty();

        var link = harness.Links.Stored!;
        link.DesktopToken.Should().BeNull();
        link.IsEnabled.Should().BeFalse();
        link.HasConsent.Should().BeTrue();

        harness.Audits.Entries.Should().Contain(
            entry => entry.EventType == AuditEventType.CloudLinkRevoked
                && entry.Actor == AuditActor.System);
    }

    [Fact]
    public async Task Activity_sharing_requires_parent_mode_and_a_link()
    {
        var anonymous = CloudLinkHarness.Create(authenticated: false);
        var withoutAuth = () => anonymous.Service.SetActivitySharingAsync(true);

        await withoutAuth.Should().ThrowAsync<ParentAuthorizationException>();

        var harness = CloudLinkHarness.Create();
        var withoutLink = () => harness.Service.SetActivitySharingAsync(true);

        await withoutLink.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Activity_sharing_records_and_clears_consent_with_audit()
    {
        var harness = CloudLinkHarness.Create();
        await harness.SeedLinkedAsync();

        await harness.Service.SetActivitySharingAsync(false);

        harness.Links.Stored!.HasActivitySharingConsent.Should().BeFalse();
        harness.Links.Stored.ActivitySharingConsentAtUtc.Should().BeNull();
        harness.Audits.Entries.Should().Contain(entry =>
            entry.EventType == AuditEventType.CloudActivitySharingChanged
            && entry.MetadataJson != null
            && entry.MetadataJson.Contains("\"enabled\":false"));

        await harness.Service.SetActivitySharingAsync(true);

        harness.Links.Stored!.HasActivitySharingConsent.Should().BeTrue();
        harness.Links.Stored.ActivitySharingConsentAtUtc.Should().Be(harness.Clock.GetUtcNow().UtcDateTime);
        harness.Links.Stored.ActivitySharingConsentVersion.Should().Be("3.0");
        harness.Audits.Entries.Should().Contain(entry =>
            entry.EventType == AuditEventType.CloudActivitySharingChanged
            && entry.MetadataJson != null
            && entry.MetadataJson.Contains("\"version\":\"3.0\"")
            && entry.MetadataJson.Contains("\"enabled\":true"));
    }

    [Fact]
    public async Task Unlink_revokes_the_device_and_stays_unlinked_after_a_restart()
    {
        var harness = CloudLinkHarness.Create();
        await harness.SeedLinkedAsync();
        QueueEvent(harness);

        await harness.Service.UnlinkAsync(deleteCloudData: false);

        harness.Sync.RevokedDevices.Should().ContainSingle();
        harness.Sync.RevokedDevices[0].DeviceId.Should().Be(FakeCloudSyncPort.DesktopDeviceId);
        harness.Sync.RevokedDevices[0].Token.Should().Be(FakeCloudSyncPort.DesktopToken);
        harness.Sync.DeleteFamilyCalls.Should().Be(0);
        harness.Outbox.Items.Should().BeEmpty();

        var link = harness.Links.Stored!;
        link.IsEnabled.Should().BeFalse();
        link.DesktopToken.Should().BeNull();
        link.FamilyId.Should().BeNull();
        link.DesktopDeviceId.Should().BeNull();
        link.HasConsent.Should().BeTrue();

        harness.Audits.Entries.Should().Contain(
            entry => entry.EventType == AuditEventType.CloudLinkRevoked);
        harness.Audits.Entries.Should().Contain(
            entry => entry.MetadataJson != null
                && entry.MetadataJson.Contains("\"remoteConfirmed\":true"));

        var networkCallsBeforeRestart = harness.Sync.Calls.Count;
        var reopened = harness.CreateService();
        var snapshot = await reopened.GetStatusAsync();

        snapshot.IsEnabled.Should().BeFalse();
        snapshot.IsLinked.Should().BeFalse();
        harness.Sync.Calls.Should().HaveCount(networkCallsBeforeRestart);
    }

    [Fact]
    public async Task Unlink_with_delete_cloud_data_calls_the_family_delete()
    {
        var harness = CloudLinkHarness.Create();
        await harness.SeedLinkedAsync();
        QueueEvent(harness);

        await harness.Service.UnlinkAsync(deleteCloudData: true);

        harness.Sync.DeleteFamilyCalls.Should().Be(1);
        harness.Sync.RevokedDevices.Should().BeEmpty();
        harness.Outbox.Items.Should().BeEmpty();
        harness.Audits.Entries.Should().Contain(
            entry => entry.EventType == AuditEventType.CloudDataDeletionRequested);

        var link = harness.Links.Stored!;
        link.DesktopToken.Should().BeNull();
        link.FamilyId.Should().BeNull();
        link.IsEnabled.Should().BeFalse();
        link.HasConsent.Should().BeTrue();
    }

    [Fact]
    public async Task Unlink_keeps_the_link_and_outbox_when_the_server_is_unreachable()
    {
        var harness = CloudLinkHarness.Create();
        await harness.SeedLinkedAsync();
        QueueEvent(harness);
        var clearsBefore = harness.Outbox.ClearAllCalls;
        harness.Sync.UnlinkFailure = new CloudSyncException(
            CloudErrorCodes.Network,
            "Không kết nối được tới máy chủ cloud.",
            isNetworkError: true);

        var unlink = async () => await harness.Service.UnlinkAsync(deleteCloudData: false);
        var exception = (await unlink.Should().ThrowAsync<CloudSyncException>()).Which;

        exception.IsNetworkError.Should().BeTrue();
        exception.Message.Should().Contain("vẫn được giữ");

        var link = harness.Links.Stored!;
        link.DesktopToken.Should().Be(FakeCloudSyncPort.DesktopToken);
        link.DesktopDeviceId.Should().Be(FakeCloudSyncPort.DesktopDeviceId);
        link.IsEnabled.Should().BeTrue();
        link.IsLinked.Should().BeTrue();
        link.LastError.Should().NotBeNullOrWhiteSpace();

        harness.Outbox.Items.Should().ContainSingle();
        harness.Outbox.ClearAllCalls.Should().Be(clearsBefore);

        harness.Audits.Entries.Should().Contain(entry =>
            entry.EventType == AuditEventType.CloudLinkRevoked
            && entry.MetadataJson != null
            && entry.MetadataJson.Contains("\"remoteConfirmed\":false"));
        harness.Logger.Warnings.Should().Contain(
            message => message.Contains(CloudErrorCodes.Network));
        harness.Logger.Warnings.Should().Contain(
            message => message.Contains("kept for retry"));
    }

    [Fact]
    public async Task Unlink_treats_a_link_already_missing_on_the_server_as_confirmed()
    {
        var harness = CloudLinkHarness.Create();
        await harness.SeedLinkedAsync();
        QueueEvent(harness);
        harness.Sync.UnlinkFailure = new CloudSyncException(
            CloudErrorCodes.NotFound,
            "Không tìm thấy thiết bị trên máy chủ cloud.",
            statusCode: 404);

        await harness.Service.UnlinkAsync(deleteCloudData: false);

        var link = harness.Links.Stored!;
        link.IsEnabled.Should().BeFalse();
        link.DesktopToken.Should().BeNull();
        harness.Outbox.Items.Should().BeEmpty();
        harness.Audits.Entries.Should().Contain(entry =>
            entry.EventType == AuditEventType.CloudLinkRevoked
            && entry.MetadataJson != null
            && entry.MetadataJson.Contains("\"remoteConfirmed\":true"));
    }

    [Fact]
    public async Task Enable_clears_events_queued_for_the_previous_link_when_switching_family_or_server()
    {
        var harness = CloudLinkHarness.Create();
        await harness.SeedLinkedAsync();
        QueueEvent(harness);

        // Simulate old link token revoked on server -> falls back to anonymous new-family pairing with a new token.
        harness.Sync.CreateFailureQueue.Enqueue(new CloudSyncException(
            CloudErrorCodes.Unauthorized,
            "Token cũ đã bị thu hồi.",
            statusCode: 401));
        harness.Sync.Session = FakeCloudSyncPort.CreatePendingSession() with
        {
            DesktopToken = "efd_new_family_desktop_token_after_reset"
        };

        await harness.EnableAsync();

        harness.Sync.CreateAuthTokens.Should().Equal(null, FakeCloudSyncPort.DesktopToken, null);
        harness.Outbox.Items.Should().BeEmpty();
        harness.Outbox.ClearAllCalls.Should().Be(2);
        harness.Links.Stored!.IsLinked.Should().BeFalse();
    }

    [Fact]
    public async Task Enable_on_active_link_attaches_additional_phone_to_existing_family_without_clearing_outbox()
    {
        var harness = CloudLinkHarness.Create();
        await harness.SeedLinkedAsync();
        QueueEvent(harness);
        var clearsBefore = harness.Outbox.ClearAllCalls;

        var pairing = await harness.Service.EnableAsync(CloudLinkHarness.Options());

        harness.Sync.CreateAuthTokens.Should().Equal(null, FakeCloudSyncPort.DesktopToken);
        harness.Sync.CreateRequests.Last().InstallationId.Should().NotBeNullOrWhiteSpace();
        harness.Outbox.Items.Should().ContainSingle();
        harness.Outbox.ClearAllCalls.Should().Be(clearsBefore);

        var link = harness.Links.Stored!;
        link.IsLinked.Should().BeTrue();
        link.FamilyId.Should().Be(FakeCloudSyncPort.FamilyId);
        link.DesktopDeviceId.Should().Be(FakeCloudSyncPort.DesktopDeviceId);
        link.PairingSessionId.Should().Be(pairing.SessionId);

        // If the additional phone pairing code expires unclaimed, the existing family link & outbox stay intact!
        harness.Clock.Advance(TimeSpan.FromMinutes(11));
        harness.Sync.PairingStatus = FakeCloudSyncPort.CreatePendingStatus()
            with { Status = CloudPairingStatus.Expired };

        var snapshot = await harness.Service.GetStatusAsync();
        snapshot.IsLinked.Should().BeTrue();
        snapshot.FamilyId.Should().Be(FakeCloudSyncPort.FamilyId);
        snapshot.ActivePairing.Should().BeNull();
        harness.Outbox.Items.Should().ContainSingle();
    }

    [Fact]
    public async Task Revoke_consent_unlinks_and_clears_the_consent_timestamp()
    {
        var harness = CloudLinkHarness.Create();
        await harness.SeedLinkedAsync();
        QueueEvent(harness);

        await harness.Service.RevokeConsentAsync();

        var link = harness.Links.Stored!;
        link.HasConsent.Should().BeFalse();
        link.ConsentAcceptedAtUtc.Should().BeNull();
        link.IsEnabled.Should().BeFalse();
        link.DesktopToken.Should().BeNull();
        harness.Outbox.Items.Should().BeEmpty();

        harness.Sync.RevokedDevices.Should().ContainSingle();
        harness.Audits.Entries.Select(entry => entry.EventType)
            .Should().Contain(AuditEventType.CloudLinkRevoked)
            .And.Contain(AuditEventType.CloudConsentRevoked);
    }

    [Fact]
    public async Task Revoke_consent_keeps_the_link_when_the_server_is_unreachable()
    {
        var harness = CloudLinkHarness.Create();
        await harness.SeedLinkedAsync();
        QueueEvent(harness);
        harness.Sync.UnlinkFailure = new CloudSyncException(
            CloudErrorCodes.Network,
            "Không kết nối được tới máy chủ cloud.",
            isNetworkError: true);

        var revoke = async () => await harness.Service.RevokeConsentAsync();
        await revoke.Should().ThrowAsync<CloudSyncException>();

        var link = harness.Links.Stored!;
        link.HasConsent.Should().BeTrue();
        link.IsEnabled.Should().BeTrue();
        link.DesktopToken.Should().Be(FakeCloudSyncPort.DesktopToken);
        harness.Outbox.Items.Should().ContainSingle();
        harness.Audits.Entries.Should().NotContain(
            entry => entry.EventType == AuditEventType.CloudConsentRevoked);
    }

    [Fact]
    public async Task Token_never_appears_in_logs_audits_or_status_snapshots()
    {
        var harness = CloudLinkHarness.Create();
        await harness.SeedLinkedAsync();

        harness.Sync.LinkStatusFailure = new CloudSyncException(
            CloudErrorCodes.Network,
            "Không kết nối được tới máy chủ cloud.");
        var snapshot = await harness.Service.GetStatusAsync();

        harness.Sync.LinkStatusFailure = null;
        harness.Sync.UnlinkFailure = new CloudSyncException(
            CloudErrorCodes.Network,
            "Không kết nối được tới máy chủ cloud.",
            isNetworkError: true);
        var unlink = async () => await harness.Service.UnlinkAsync(deleteCloudData: true);
        await unlink.Should().ThrowAsync<CloudSyncException>();

        var text = string.Join(
                "\n",
                harness.Audits.Entries.Select(entry => $"{entry.Description}\n{entry.MetadataJson}"))
            + string.Join("\n", harness.Logger.Warnings)
            + snapshot.ToString();

        text.Should().NotContain(FakeCloudSyncPort.DesktopToken);
        text.Should().NotContain(FakeCloudSyncPort.PairingCode);
    }

    [Fact]
    public async Task Unlink_with_null_desktop_device_id_revokes_current_token_on_server()
    {
        var harness = CloudLinkHarness.Create();
        await harness.Service.AcceptConsentAsync();
        await harness.Service.EnableAsync(CloudLinkHarness.Options());

        // Right after EnableAsync (before mobile claim), DesktopDeviceId is null while DesktopToken is active.
        harness.Links.Stored!.DesktopDeviceId.Should().BeNull();
        harness.Links.Stored.DesktopToken.Should().Be(FakeCloudSyncPort.DesktopToken);

        await harness.Service.UnlinkAsync(deleteCloudData: false);

        harness.Sync.RevokedSelfTokens.Should().ContainSingle()
            .Which.Should().Be(FakeCloudSyncPort.DesktopToken);
        harness.Links.Stored.IsEnabled.Should().BeFalse();
        harness.Links.Stored.DesktopToken.Should().BeNull();
    }

    [Fact]
    public async Task Unlink_with_null_desktop_device_id_keeps_link_when_server_revoke_fails()
    {
        var harness = CloudLinkHarness.Create();
        await harness.Service.AcceptConsentAsync();
        await harness.Service.EnableAsync(CloudLinkHarness.Options());
        harness.Sync.UnlinkFailure = new CloudSyncException(
            CloudErrorCodes.Network,
            "Không kết nối được tới máy chủ cloud.",
            isNetworkError: true);

        var act = () => harness.Service.UnlinkAsync(deleteCloudData: false);
        await act.Should().ThrowAsync<CloudSyncException>();

        harness.Sync.RevokedSelfTokens.Should().ContainSingle();
        harness.Links.Stored!.IsEnabled.Should().BeTrue();
        harness.Links.Stored.DesktopToken.Should().Be(FakeCloudSyncPort.DesktopToken);
    }

    [Fact]
    public async Task Background_unauthenticated_pairing_completion_links_desktop_with_System_audit_and_never_auto_pins_X25519_snapshot_key()
    {
        var harness = CloudLinkHarness.Create(authenticated: true);
        var trustedRepo = new InMemoryTrustedDeviceRepository();
        var linkChangedCount = 0;
        var service = new EduFocus.UseCases.Cloud.CloudLinkService(
            harness.Links,
            harness.Outbox,
            harness.Sync,
            harness.Session,
            harness.Audits,
            harness.Correlation,
            harness.Logger,
            harness.Clock,
            onLinkChanged: () => linkChangedCount++,
            trustedDevices: trustedRepo);

        await service.AcceptConsentAsync();
        await service.EnableAsync(CloudLinkHarness.Options());
        linkChangedCount.Should().Be(1);

        // Parent closes/locks Parent Mode BEFORE scanning QR on phone:
        harness.Session.Lock();
        harness.Session.IsAuthenticated.Should().BeFalse();

        // Phone claims the pairing code and uploads its X25519 public key:
        var validX25519Bytes = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        var validX25519Pub = Convert.ToBase64String(validX25519Bytes);
        var validX25519Fp = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(validX25519Bytes));
        harness.Sync.PairingStatus = FakeCloudSyncPort.CreateClaimedStatus();
        harness.Sync.RemoteStatus = FakeCloudSyncPort.CreateRemoteStatus();
        harness.Sync.RemoteSnapshotKeys =
        [
            new CloudRemoteSnapshotKey(
                FakeCloudSyncPort.MobileDeviceId,
                "Điện thoại của mẹ",
                "android",
                validX25519Pub,
                validX25519Fp,
                CloudLinkHarness.Start.UtcDateTime),
        ];

        var snapshot = await service.GetStatusAsync();

        snapshot.IsLinked.Should().BeTrue();
        harness.Links.Stored!.IsLinked.Should().BeTrue();
        linkChangedCount.Should().Be(2);

        var enabledAudit = harness.Audits.Entries.Single(e => e.EventType == AuditEventType.CloudLinkEnabled);
        enabledAudit.Actor.Should().Be(AuditActor.System);
        enabledAudit.MetadataJson.Should().Contain("\"completedInBackground\":true");

        // Security invariant: unauthenticated background completion MUST NOT auto-pin X25519 snapshot keys!
        (await trustedRepo.ListAsync()).Should().BeEmpty();
        snapshot.TrustedSnapshotDevices.Should().ContainSingle()
            .Which.HasRemoteKeyConflict.Should().BeTrue();
    }

    [Fact]
    public async Task Parent_authenticated_pairing_auto_pins_the_new_phone_key_even_when_another_phone_is_already_approved()
    {
        var harness = CloudLinkHarness.Create(authenticated: true);
        var trustedRepo = new InMemoryTrustedDeviceRepository();
        var service = new EduFocus.UseCases.Cloud.CloudLinkService(
            harness.Links,
            harness.Outbox,
            harness.Sync,
            harness.Session,
            harness.Audits,
            harness.Correlation,
            harness.Logger,
            harness.Clock,
            trustedDevices: trustedRepo);

        await service.AcceptConsentAsync();
        await service.EnableAsync(CloudLinkHarness.Options());

        // An older phone remains approved in the family.
        var oldDeviceId = Guid.NewGuid();
        var oldKeyBytes = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        await trustedRepo.UpsertAsync(CloudTrustedDevice.PinNew(
            oldDeviceId,
            "Điện thoại cũ",
            "android",
            Convert.ToBase64String(oldKeyBytes),
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(oldKeyBytes)),
            CloudLinkHarness.Start.UtcDateTime,
            approvedByParent: true));

        var newKeyBytes = Enumerable.Range(33, 32).Select(i => (byte)i).ToArray();
        var newKeyBase64 = Convert.ToBase64String(newKeyBytes);
        var newFingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(newKeyBytes));
        harness.Sync.PairingStatus = FakeCloudSyncPort.CreateClaimedStatus();
        harness.Sync.RemoteStatus = FakeCloudSyncPort.CreateRemoteStatus();
        harness.Sync.RemoteSnapshotKeys =
        [
            new CloudRemoteSnapshotKey(
                FakeCloudSyncPort.MobileDeviceId,
                "Điện thoại mới",
                "android",
                newKeyBase64,
                newFingerprint,
                CloudLinkHarness.Start.UtcDateTime),
        ];

        var snapshot = await service.GetStatusAsync();

        var pinned = await trustedRepo.GetByDeviceIdAsync(FakeCloudSyncPort.MobileDeviceId);
        pinned.Should().NotBeNull();
        pinned!.ApprovedByParentAtUtc.Should().NotBeNull();
        pinned.SnapshotPublicKeyBase64.Should().Be(newKeyBase64);
        pinned.KeyFingerprintSha256.Should().Be(newFingerprint);
        (await trustedRepo.GetByDeviceIdAsync(oldDeviceId)).Should().NotBeNull();

        snapshot.TrustedSnapshotDevices.Should().Contain(
            d => d.DeviceId == FakeCloudSyncPort.MobileDeviceId && !d.HasRemoteKeyConflict);
    }

    [Fact]
    public async Task Parent_authenticated_pairing_auto_approves_a_rotated_key_for_the_same_phone()
    {
        var harness = CloudLinkHarness.Create(authenticated: true);
        var trustedRepo = new InMemoryTrustedDeviceRepository();
        var service = new EduFocus.UseCases.Cloud.CloudLinkService(
            harness.Links,
            harness.Outbox,
            harness.Sync,
            harness.Session,
            harness.Audits,
            harness.Correlation,
            harness.Logger,
            harness.Clock,
            trustedDevices: trustedRepo);

        await service.AcceptConsentAsync();
        await service.EnableAsync(CloudLinkHarness.Options());

        var oldKeyBytes = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        await trustedRepo.UpsertAsync(CloudTrustedDevice.PinNew(
            FakeCloudSyncPort.MobileDeviceId,
            "Điện thoại của mẹ",
            "android",
            Convert.ToBase64String(oldKeyBytes),
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(oldKeyBytes)),
            CloudLinkHarness.Start.UtcDateTime,
            approvedByParent: true));

        var newKeyBytes = Enumerable.Range(33, 32).Select(i => (byte)i).ToArray();
        var newKeyBase64 = Convert.ToBase64String(newKeyBytes);
        var newFingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(newKeyBytes));
        harness.Sync.PairingStatus = FakeCloudSyncPort.CreateClaimedStatus();
        harness.Sync.RemoteStatus = FakeCloudSyncPort.CreateRemoteStatus();
        harness.Sync.RemoteSnapshotKeys =
        [
            new CloudRemoteSnapshotKey(
                FakeCloudSyncPort.MobileDeviceId,
                "Điện thoại của mẹ",
                "android",
                newKeyBase64,
                newFingerprint,
                CloudLinkHarness.Start.UtcDateTime),
        ];

        await service.GetStatusAsync();

        var pinned = await trustedRepo.GetByDeviceIdAsync(FakeCloudSyncPort.MobileDeviceId);
        pinned.Should().NotBeNull();
        pinned!.ApprovedByParentAtUtc.Should().NotBeNull();
        pinned.SnapshotPublicKeyBase64.Should().Be(newKeyBase64);
        pinned.KeyFingerprintSha256.Should().Be(newFingerprint);
    }

    private sealed class InMemoryTrustedDeviceRepository : EduFocus.Ports.Outbound.Persistence.ICloudTrustedDeviceRepository
    {
        private readonly Dictionary<Guid, CloudTrustedDevice> _items = [];

        public Task<IReadOnlyList<CloudTrustedDevice>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CloudTrustedDevice>>(_items.Values.ToList());

        public Task<CloudTrustedDevice?> GetByDeviceIdAsync(Guid deviceId, CancellationToken cancellationToken = default) =>
            Task.FromResult(_items.GetValueOrDefault(deviceId));

        public Task UpsertAsync(CloudTrustedDevice device, CancellationToken cancellationToken = default)
        {
            _items[device.DeviceId] = device;
            return Task.CompletedTask;
        }

        public Task DeleteByDeviceIdAsync(Guid deviceId, CancellationToken cancellationToken = default)
        {
            _items.Remove(deviceId);
            return Task.CompletedTask;
        }

        public Task ClearAsync(CancellationToken cancellationToken = default)
        {
            _items.Clear();
            return Task.CompletedTask;
        }
    }

    private static void QueueEvent(CloudLinkHarness harness) =>
        harness.Outbox.Items.Add(CloudOutboxEvent.Create(
            Guid.NewGuid().ToString("D"),
            "daily_summary",
            "{\"sessionsCount\":1}",
            harness.Clock.GetUtcNow().UtcDateTime));

    private static Func<Task> EnableAsync(
        EduFocus.UseCases.Cloud.CloudLinkService service,
        string cloudBaseUrl = "https://cloud.example.com") =>
        async () => await service.EnableAsync(CloudLinkHarness.Options(cloudBaseUrl));
}
