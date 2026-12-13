using System.Text.Json;
using EduFocus.Ports.DTOs;

namespace EduFocus.Ports.Outbound.Cloud;

public enum CloudEventOutcome
{
    Applied,
    Duplicate,
    Rejected,
}

public sealed record CloudSyncEvent(
    string ClientEventId,
    string Type,
    DateTimeOffset OccurredAtUtc,
    JsonElement Payload);

public sealed record CloudSyncEventResult(
    string ClientEventId,
    CloudEventOutcome Outcome,
    string? Code,
    string? Message);

public sealed record CloudSyncBatchResult(
    IReadOnlyList<CloudSyncEventResult> Results,
    DateTimeOffset ServerTimeUtc);

public sealed record CloudPairingRequest(
    string DesktopName,
    string Platform,
    string? AppVersion,
    string? TimeZoneId,
    string? InstallationId = null);

public sealed record CloudPairingSession(
    Guid SessionId,
    string Code,
    string PairingUri,
    DateTime ExpiresAtUtc,
    string DesktopToken,
    string CloudBaseUrl);

public enum CloudPairingStatus
{
    Pending,
    Claimed,
    Expired,
    Cancelled,
}

public sealed record CloudPairingSessionStatus(
    Guid SessionId,
    CloudPairingStatus Status,
    DateTime ExpiresAtUtc,
    DateTime? ClaimedAtUtc,
    string? MobileDeviceName,
    Guid? MobileDeviceId);

public sealed record CloudRemoteDevice(
    Guid Id,
    string Kind,
    string Name,
    string Platform,
    DateTime CreatedAtUtc,
    DateTime? LastSeenAtUtc,
    bool IsRevoked);

public sealed record CloudRemoteLinkStatus(
    bool Linked,
    Guid? FamilyId,
    Guid? DeviceId,
    string? TimeZoneId,
    DateTime? LinkedAtUtc,
    DateTime? LastSyncAtUtc,
    int PendingSyncEvents,
    IReadOnlyList<CloudRemoteDevice> Devices);

public enum CloudRemoteCommandKind
{
    EnableProtection,
    DisableProtection,
    CaptureSnapshot,
}

public enum CloudCommandPollFilter
{
    All = 0,
    ProtectionOnly = 1,
    SnapshotOnly = 2,
    Paused = 3,
}

public enum CloudRemoteCommandOutcome
{
    Succeeded,
    Failed,
    Expired,
}

public sealed record CloudRemoteCommand(
    Guid Id,
    Guid TargetDeviceId,
    Guid RequestedByDeviceId,
    CloudRemoteCommandKind Kind,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset? ServerTimeUtc,
    DesktopSnapshotMode? SnapshotMode = null);

public sealed record CloudRemoteCommandResult(
    CloudRemoteCommandOutcome Status,
    string Code,
    string? Message = null);

public sealed record CloudRemoteSnapshotKey(
    Guid DeviceId,
    string DisplayName,
    string Platform,
    string PublicKeyBase64,
    string KeyFingerprintSha256,
    DateTime UpdatedAtUtc);
