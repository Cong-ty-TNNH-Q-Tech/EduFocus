using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;

namespace EduFocus.WPF.Tests.TestSupport;

internal sealed class FakeCloudLinkUseCase : ICloudLinkUseCase
{
    public CloudLinkStatusSnapshot Snapshot { get; set; } = CloudTestData.Empty();

    public CloudPairingInfo? Pairing { get; set; }

    public int GetStatusCalls { get; private set; }

    public int AcceptConsentCalls { get; private set; }

    public int EnableCalls { get; private set; }

    public int UnlinkCalls { get; private set; }

    public int ActivitySharingCalls { get; private set; }

    public bool? LastActivitySharingEnabled { get; private set; }

    public int SnapshotConsentCalls { get; private set; }

    public (bool Screen, bool Webcam)? LastSnapshotConsent { get; private set; }

    public Guid? LastApprovedTrustedDeviceId { get; private set; }

    public bool? LastDeleteCloudData { get; private set; }

    public CloudLinkOptions? LastOptions { get; private set; }

    public Exception? ThrowOnEnable { get; set; }

    public Exception? ThrowOnUnlink { get; set; }

    public Task<CloudLinkStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        GetStatusCalls++;
        return Task.FromResult(Snapshot);
    }

    public Task AcceptConsentAsync(CancellationToken cancellationToken = default)
    {
        AcceptConsentCalls++;
        Snapshot = Snapshot with
        {
            HasConsent = true,
            ConsentAcceptedAtUtc = DateTime.UtcNow
        };

        return Task.CompletedTask;
    }

    public Task RevokeConsentAsync(CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<CloudPairingInfo> EnableAsync(
        CloudLinkOptions options,
        CancellationToken cancellationToken = default)
    {
        EnableCalls++;
        LastOptions = options;

        if (ThrowOnEnable is not null)
            throw ThrowOnEnable;

        var pairing = Pairing ?? new CloudPairingInfo(
            Guid.NewGuid(),
            "ABCD2345",
            DateTime.UtcNow.AddMinutes(10),
            "edufocus://pair?v=1&s=session&c=ABCD2345",
            options.CloudBaseUrl);

        Snapshot = Snapshot with
        {
            IsEnabled = true,
            HasConsent = true,
            CloudBaseUrl = options.CloudBaseUrl,
            ActivePairing = pairing
        };

        return Task.FromResult(pairing);
    }

    public Task SetActivitySharingAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        ActivitySharingCalls++;
        LastActivitySharingEnabled = enabled;
        Snapshot = Snapshot with
        {
            HasActivitySharingConsent = enabled,
            ActivitySharingConsentAtUtc = enabled ? DateTime.UtcNow : null
        };

        return Task.CompletedTask;
    }

    public Task SetSnapshotConsentAsync(
        bool screenEnabled,
        bool webcamEnabled,
        CancellationToken cancellationToken = default)
    {
        SnapshotConsentCalls++;
        LastSnapshotConsent = (screenEnabled, webcamEnabled);
        Snapshot = Snapshot with
        {
            HasScreenSnapshotConsent = screenEnabled,
            HasWebcamSnapshotConsent = webcamEnabled,
            ScreenSnapshotConsentAtUtc = screenEnabled ? DateTime.UtcNow : null,
            WebcamSnapshotConsentAtUtc = webcamEnabled ? DateTime.UtcNow : null,
        };
        return Task.CompletedTask;
    }

    public Task ApproveTrustedSnapshotKeyAsync(
        Guid deviceId,
        CancellationToken cancellationToken = default)
    {
        LastApprovedTrustedDeviceId = deviceId;
        var updatedDevices = (Snapshot.TrustedSnapshotDevices ?? [])
            .Select(d => d.DeviceId == deviceId ? d with { HasRemoteKeyConflict = false } : d)
            .ToList();
        Snapshot = Snapshot with { TrustedSnapshotDevices = updatedDevices };
        return Task.CompletedTask;
    }

    public Task UnlinkAsync(bool deleteCloudData, CancellationToken cancellationToken = default)
    {
        UnlinkCalls++;
        LastDeleteCloudData = deleteCloudData;

        if (ThrowOnUnlink is not null)
            throw ThrowOnUnlink;

        // Only a confirmed unlink clears local state; a remote failure keeps
        // the link so the parent can retry the server revoke.
        Snapshot = CloudTestData.Disabled(hasConsent: true);
        return Task.CompletedTask;
    }
}
