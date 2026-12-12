using System.Text.Json.Serialization;
using EduFocus.Cloud.Contracts.Snapshots;

namespace EduFocus.Cloud.Contracts.Commands;

[JsonConverter(typeof(JsonStringEnumConverter<RemoteCommandKind>))]
public enum RemoteCommandKind
{
    [JsonStringEnumMemberName("enable_protection")]
    EnableProtection,

    [JsonStringEnumMemberName("disable_protection")]
    DisableProtection,

    [JsonStringEnumMemberName("capture_snapshot")]
    CaptureSnapshot,
}

[JsonConverter(typeof(JsonStringEnumConverter<RemoteCommandStatus>))]
public enum RemoteCommandStatus
{
    [JsonStringEnumMemberName("pending")]
    Pending,

    [JsonStringEnumMemberName("delivered")]
    Delivered,

    [JsonStringEnumMemberName("succeeded")]
    Succeeded,

    [JsonStringEnumMemberName("failed")]
    Failed,

    [JsonStringEnumMemberName("expired")]
    Expired,

    [JsonStringEnumMemberName("cancelled")]
    Cancelled,
}

[JsonConverter(typeof(JsonStringEnumConverter<RemoteCommandOutcome>))]
public enum RemoteCommandOutcome
{
    [JsonStringEnumMemberName("succeeded")]
    Succeeded,

    [JsonStringEnumMemberName("failed")]
    Failed,

    [JsonStringEnumMemberName("expired")]
    Expired,
}

public sealed record CreateCommandRequest(
    RemoteCommandKind Kind,
    Guid TargetDeviceId,
    bool ReplacePending = true,
    SnapshotCaptureMode? SnapshotMode = null);

public sealed record ReportCommandResultRequest(
    RemoteCommandOutcome Status,
    string? Code = null,
    string? Message = null);

public sealed record CommandDto(
    Guid Id,
    Guid TargetDeviceId,
    Guid RequestedByDeviceId,
    RemoteCommandKind Kind,
    RemoteCommandStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset? DeliveredAtUtc = null,
    DateTimeOffset? CompletedAtUtc = null,
    string? ResultCode = null,
    string? ResultMessage = null,
    DateTimeOffset? ServerTimeUtc = null,
    SnapshotCaptureMode? SnapshotMode = null,
    DateTimeOffset? PayloadReadyAtUtc = null);
