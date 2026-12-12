using EduFocus.Ports.DTOs;

namespace EduFocus.Ports.Inbound;

/// <summary>
/// Optional cloud relay link (UC15, UC18, ADR-20). Every method that changes
/// state requires an authenticated Parent Mode session; reading status is safe
/// without one and never contacts the network while the cloud is disabled.
/// </summary>
public interface ICloudLinkUseCase
{
    Task<CloudLinkStatusSnapshot> GetStatusAsync(CancellationToken cancellationToken = default);

    Task AcceptConsentAsync(CancellationToken cancellationToken = default);

    Task RevokeConsentAsync(CancellationToken cancellationToken = default);

    Task<CloudPairingInfo> EnableAsync(
        CloudLinkOptions options,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Separate opt-in for app/website names. Enabling requires a paired link
    /// and the existing cloud consent; disabling stops future detail uploads.
    /// </summary>
    Task SetActivitySharingAsync(bool enabled, CancellationToken cancellationToken = default);

    Task SetSnapshotConsentAsync(
        bool screenEnabled,
        bool webcamEnabled,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    Task ApproveTrustedSnapshotKeyAsync(
        Guid deviceId,
        CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    Task UnlinkAsync(bool deleteCloudData, CancellationToken cancellationToken = default);
}
