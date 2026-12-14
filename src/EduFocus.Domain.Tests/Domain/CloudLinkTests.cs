using EduFocus.Domain.Entities;
using EduFocus.Domain.Privacy;
using FluentAssertions;

namespace EduFocus.Domain.Tests.Domain;

public sealed class CloudLinkTests
{
    private static readonly DateTime Now = new(2026, 11, 17, 9, 0, 0, DateTimeKind.Utc);
    private static readonly Guid SessionId = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
    private static readonly Guid FamilyId = Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7");
    private static readonly Guid DeviceId = Guid.Parse("3f2504e0-4f89-41d3-9a0c-0305e82c3301");
    private const string Token = "efd_desktop_token_must_never_leak";

    [Fact]
    public void CreateDefault_is_disabled_without_consent_or_tokens()
    {
        var link = CloudLink.CreateDefault(Now);

        link.IsEnabled.Should().BeFalse();
        link.HasConsent.Should().BeFalse();
        link.IsLinked.Should().BeFalse();
        link.DesktopToken.Should().BeNull();
        link.CloudBaseUrl.Should().BeNull();
        link.ConsentAcceptedAtUtc.Should().BeNull();
        link.ConsentVersion.Should().BeNull();
        link.HasActivitySharingConsent.Should().BeFalse();
        link.ActivitySharingConsentAtUtc.Should().BeNull();
        link.ActivitySharingConsentVersion.Should().BeNull();
        link.CreatedAtUtc.Should().Be(Now);
        link.UpdatedAtUtc.Should().Be(Now);
    }

    [Fact]
    public void Activity_sharing_requires_a_link_and_cloud_consent()
    {
        var unlinked = Consented();
        var withoutLink = () => unlinked.RecordActivitySharingConsent(Now.AddMinutes(1));

        withoutLink.Should().Throw<InvalidOperationException>();

        var noConsent = CloudLink.CreateDefault(Now);
        var noCloudConsent = () => noConsent.RecordActivitySharingConsent(Now.AddMinutes(1));

        noCloudConsent.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Activity_sharing_consent_is_recorded_and_revoked()
    {
        var link = Linked();

        link.RevokeActivitySharingConsent(Now.AddMinutes(1));
        link.HasActivitySharingConsent.Should().BeFalse();
        link.ActivitySharingConsentVersion.Should().BeNull();

        link.RecordActivitySharingConsent(Now.AddMinutes(2), PrivacyNoticeVersion.Current);

        link.HasActivitySharingConsent.Should().BeTrue();
        link.ActivitySharingConsentAtUtc.Should().Be(Now.AddMinutes(2));
        link.ActivitySharingConsentVersion.Should().Be(PrivacyNoticeVersion.Current);

        link.RevokeActivitySharingConsent(Now.AddMinutes(3));

        link.HasActivitySharingConsent.Should().BeFalse();
        link.ActivitySharingConsentAtUtc.Should().BeNull();
        link.ActivitySharingConsentVersion.Should().BeNull();
    }

    [Fact]
    public void BeginPairing_requires_consent()
    {
        var link = CloudLink.CreateDefault(Now);

        var act = () => link.BeginPairing(
            "https://cloud.example.com",
            SessionId,
            "ABCD2345",
            Token,
            Now.AddMinutes(10),
            Now);

        act.Should().Throw<InvalidOperationException>();
        link.DesktopToken.Should().BeNull();
    }

    [Fact]
    public void BeginPairing_stores_the_token_and_blocks_a_second_active_session()
    {
        var link = Consented();

        link.BeginPairing("https://cloud.example.com/", SessionId, "abcd2345", Token, Now.AddMinutes(10), Now);

        link.IsEnabled.Should().BeTrue();
        link.CloudBaseUrl.Should().Be("https://cloud.example.com");
        link.DesktopToken.Should().Be(Token);
        link.PairingCode.Should().Be("ABCD2345");
        link.PairingSessionId.Should().Be(SessionId);
        link.HasActivePairing(Now.AddMinutes(5)).Should().BeTrue();

        var act = () => link.BeginPairing(
            "https://cloud.example.com",
            Guid.NewGuid(),
            "WXYZ2345",
            "efd_other",
            Now.AddMinutes(10),
            Now.AddMinutes(1));

        act.Should().Throw<InvalidOperationException>();
        link.DesktopToken.Should().Be(Token);
    }

    [Fact]
    public void BeginPairing_accepts_a_new_session_after_the_previous_one_expires()
    {
        var link = Consented();
        link.BeginPairing("https://cloud.example.com", SessionId, "ABCD2345", Token, Now.AddMinutes(10), Now);

        var later = Now.AddMinutes(11);
        var newSessionId = Guid.NewGuid();
        link.BeginPairing("https://cloud.example.com", newSessionId, "WXYZ2345", "efd_new", later.AddMinutes(10), later);

        link.PairingSessionId.Should().Be(newSessionId);
        link.DesktopToken.Should().Be("efd_new");
    }

    [Fact]
    public void CompletePairing_drops_the_pairing_code_and_marks_the_link()
    {
        var link = Consented();
        link.BeginPairing("https://cloud.example.com", SessionId, "ABCD2345", Token, Now.AddMinutes(10), Now);

        link.CompletePairing(FamilyId, DeviceId, Now.AddSeconds(20), Now.AddSeconds(20));

        link.IsLinked.Should().BeTrue();
        link.FamilyId.Should().Be(FamilyId);
        link.DesktopDeviceId.Should().Be(DeviceId);
        link.LinkedAtUtc.Should().Be(Now.AddSeconds(20));
        link.PairingSessionId.Should().BeNull();
        link.PairingCode.Should().BeNull();
        link.PairingExpiresAtUtc.Should().BeNull();
        link.HasActivitySharingConsent.Should().BeTrue();
        link.ActivitySharingConsentAtUtc.Should().Be(Now.AddSeconds(20));
        link.HasScreenSnapshotConsent.Should().BeTrue();
        link.HasWebcamSnapshotConsent.Should().BeTrue();
        link.ScreenSnapshotConsentAtUtc.Should().Be(Now.AddSeconds(20));
        link.WebcamSnapshotConsentAtUtc.Should().Be(Now.AddSeconds(20));
        link.SnapshotConsentVersion.Should().Be(PrivacyNoticeVersion.Current);
    }

    [Fact]
    public void Unlink_clears_every_identifier_but_keeps_consent()
    {
        var link = Linked();

        link.Unlink(Now.AddMinutes(1));

        link.IsEnabled.Should().BeFalse();
        link.IsLinked.Should().BeFalse();
        link.DesktopToken.Should().BeNull();
        link.FamilyId.Should().BeNull();
        link.DesktopDeviceId.Should().BeNull();
        link.LinkedAtUtc.Should().BeNull();
        link.LastSyncAtUtc.Should().BeNull();
        link.HasConsent.Should().BeTrue();
        link.ConsentAcceptedAtUtc.Should().Be(Now);
        link.ConsentVersion.Should().Be(PrivacyNoticeVersion.Current);
        link.HasActivitySharingConsent.Should().BeFalse();
        link.ActivitySharingConsentAtUtc.Should().BeNull();
        link.ActivitySharingConsentVersion.Should().BeNull();
    }

    [Fact]
    public void RevokeConsent_requires_a_disabled_link_and_clears_consent()
    {
        var link = Linked();

        var whileEnabled = () => link.RevokeConsent(Now.AddMinutes(1));
        whileEnabled.Should().Throw<InvalidOperationException>();

        link.Unlink(Now.AddMinutes(1));
        link.RevokeConsent(Now.AddMinutes(2));

        link.HasConsent.Should().BeFalse();
        link.ConsentAcceptedAtUtc.Should().BeNull();
        link.ConsentVersion.Should().BeNull();
        link.HasActivitySharingConsent.Should().BeFalse();
        link.ActivitySharingConsentAtUtc.Should().BeNull();
        link.ActivitySharingConsentVersion.Should().BeNull();
    }

    [Fact]
    public void RecordError_limits_length_and_strips_control_characters()
    {
        var link = Consented();
        var noisy = "lỗi\nmạng\t" + new string('x', 800);

        link.RecordError(noisy, Now.AddMinutes(1));

        link.LastError.Should().NotBeNull();
        link.LastError!.Length.Should().BeLessThanOrEqualTo(CloudLink.MaxErrorLength);
        link.LastError.Should().NotContain("\n");
        link.LastError.Should().NotContain("\t");
    }

    [Fact]
    public void Timestamps_cannot_move_backwards()
    {
        var link = Consented();

        var act = () => link.RecordConsent(Now.AddMinutes(-1));

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Adding_additional_phone_to_existing_family_never_reenables_revoked_activity_sharing_consent()
    {
        var link = Linked();
        link.RevokeActivitySharingConsent(Now.AddMinutes(1));
        link.SetSnapshotConsent(screenEnabled: true, webcamEnabled: false, Now.AddMinutes(2));

        link.HasActivitySharingConsent.Should().BeFalse();
        link.HasScreenSnapshotConsent.Should().BeTrue();

        var secondSessionId = Guid.NewGuid();
        link.BeginAdditionalPhonePairing(secondSessionId, "WXYZ6789", Now.AddMinutes(12), Now.AddMinutes(3));
        link.CompletePairing(FamilyId, DeviceId, Now.AddMinutes(4), Now.AddMinutes(4));

        link.IsLinked.Should().BeTrue();
        link.HasActivitySharingConsent.Should().BeFalse("pairing a 2nd phone must not silently re-enable opted-out activity sharing");
        link.ActivitySharingConsentAtUtc.Should().BeNull();
        link.HasScreenSnapshotConsent.Should().BeTrue();
        link.HasWebcamSnapshotConsent.Should().BeFalse();
    }

    private static CloudLink Consented()
    {
        var link = CloudLink.CreateDefault(Now);
        link.RecordConsent(Now);
        return link;
    }

    private static CloudLink Linked()
    {
        var link = Consented();
        link.BeginPairing("https://cloud.example.com", SessionId, "ABCD2345", Token, Now.AddMinutes(10), Now);
        link.CompletePairing(FamilyId, DeviceId, Now.AddSeconds(20), Now.AddSeconds(20));
        link.RecordSync(Now.AddSeconds(30), Now.AddSeconds(30));
        return link;
    }
}
