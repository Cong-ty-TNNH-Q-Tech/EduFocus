using System.Text.Json.Serialization;

namespace EduFocus.Cloud.Contracts.Snapshots;

[JsonConverter(typeof(JsonStringEnumConverter<SnapshotCaptureMode>))]
public enum SnapshotCaptureMode
{
    [JsonStringEnumMemberName("screen")]
    Screen,

    [JsonStringEnumMemberName("webcam")]
    Webcam,

    [JsonStringEnumMemberName("both")]
    Both,
}

public static class SnapshotPartStatuses
{
    public const string Ok = "ok";
    public const string DesktopLocked = "desktop_locked";
    public const string CameraBusyOnlineClass = "camera_busy_online_class";
    public const string NoCameraHardware = "no_camera_hardware";
    public const string DisabledByConsent = "disabled_by_consent";
    public const string NotRequested = "not_requested";
    public const string CaptureFailed = "capture_failed";
}

public static class SnapshotCommandResultCodes
{
    public const string Ok = "ok";
    public const string ProtectionInactive = "protection_inactive";
    public const string ConsentNotGranted = "consent_not_granted";
    public const string UntrustedRecipientKey = "untrusted_recipient_key";
    public const string LicenseRequired = "upgrade_required_live_snapshot";
    public const string DesktopLocked = "desktop_locked";
    public const string CaptureFailed = "capture_failed";
}

public sealed record RegisterSnapshotKeyRequest(
    string PublicKeyBase64,
    string Algorithm = SnapshotEnvelopeCrypto.AlgorithmId);

public sealed record DeviceSnapshotKeyDto(
    Guid DeviceId,
    string DisplayName,
    string Platform,
    string PublicKeyBase64,
    string KeyFingerprintSha256,
    DateTimeOffset UpdatedAtUtc);

public sealed record DeviceSnapshotKeysResponse(
    IReadOnlyList<DeviceSnapshotKeyDto> Devices,
    DateTimeOffset ServerTimeUtc);

public sealed record SnapshotPayloadManifestDto(
    Guid CommandId,
    DateTimeOffset CapturedAtUtc,
    SnapshotCaptureMode CaptureMode,
    string ScreenStatus,
    string? ScreenJpegBase64,
    int? ScreenWidth,
    int? ScreenHeight,
    string WebcamStatus,
    string? WebcamJpegBase64,
    int? WebcamWidth,
    int? WebcamHeight);

/// <summary>
/// Zero-string decrypted manifest representation (<c>ADR-24 §3.4</c>) whose JPEG payloads
/// are decoded directly from zeroed UTF-8 spans into mutable <c>byte[]</c> buffers so no
/// immutable Base64 <see cref="string"/> ever lands on the managed Large Object Heap.
/// </summary>
public sealed record DecryptedSnapshotManifestBytes(
    Guid CommandId,
    DateTimeOffset CapturedAtUtc,
    SnapshotCaptureMode CaptureMode,
    string ScreenStatus,
    byte[]? ScreenJpegBytes,
    int? ScreenWidth,
    int? ScreenHeight,
    string WebcamStatus,
    byte[]? WebcamJpegBytes,
    int? WebcamWidth,
    int? WebcamHeight);

public sealed record SnapshotUploadResponseDto(
    Guid CommandId,
    int ByteLength,
    DateTimeOffset ExpiresAtUtc);
