using EduFocus.Ports.DTOs;

namespace EduFocus.Ports.Outbound.Cloud;

/// <summary>
/// HTTP boundary for the optional cloud relay (pairing, link status, revoke).
/// Implementations must apply a 15 second timeout, TLS, a stable
/// <c>EduFocus/{version}</c> User-Agent and must never log tokens. The outbox
/// worker (#87) reuses this port for sync ingestion.
/// </summary>
public interface ICloudSyncPort
{
    Task<CloudPairingSession> CreatePairingSessionAsync(
        Uri cloudBaseUrl,
        CloudPairingRequest request,
        CancellationToken cancellationToken = default);

    Task<CloudPairingSession> CreatePairingSessionAsync(
        Uri cloudBaseUrl,
        CloudPairingRequest request,
        string? existingDesktopToken,
        CancellationToken cancellationToken = default) =>
        CreatePairingSessionAsync(cloudBaseUrl, request, cancellationToken);

    Task<CloudPairingSessionStatus> GetPairingSessionStatusAsync(
        Uri cloudBaseUrl,
        Guid sessionId,
        string desktopToken,
        CancellationToken cancellationToken = default);

    Task<CloudRemoteLinkStatus> GetLinkStatusAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        CancellationToken cancellationToken = default);

    Task<CloudSyncBatchResult> SendEventsAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        IReadOnlyList<CloudSyncEvent> events,
        CancellationToken cancellationToken = default);

    Task RevokeDeviceAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        Guid deviceId,
        CancellationToken cancellationToken = default);

    Task RevokeCurrentDeviceAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    Task DeleteFamilyAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        CancellationToken cancellationToken = default);

    Task<CloudRemoteCommand?> PollPendingCommandAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        int waitSeconds,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<CloudRemoteCommand?>(null);

    Task<CloudRemoteCommand?> PollPendingCommandAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        int waitSeconds,
        CloudCommandPollFilter filter,
        CancellationToken cancellationToken = default) =>
        PollPendingCommandAsync(cloudBaseUrl, desktopToken, waitSeconds, cancellationToken);

    Task ReportCommandResultAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        Guid commandId,
        CloudRemoteCommandResult result,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    Task<CloudLicenseLeaseDto?> FetchLicenseLeaseAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<CloudLicenseLeaseDto?>(null);

    Task<IReadOnlyList<CloudRemoteSnapshotKey>> GetFamilySnapshotKeysAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<CloudRemoteSnapshotKey>>([]);

    Task UploadEncryptedSnapshotAsync(
        Uri cloudBaseUrl,
        string desktopToken,
        Guid commandId,
        byte[] encryptedEnvelope,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
