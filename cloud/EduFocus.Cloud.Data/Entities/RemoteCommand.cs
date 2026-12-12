namespace EduFocus.Cloud.Data.Entities;

public enum RemoteCommandKind
{
    EnableProtection,
    DisableProtection,
    CaptureSnapshot,
}

public enum SnapshotMode
{
    Screen,
    Webcam,
    Both,
}

public enum RemoteCommandStatus
{
    Pending,
    Delivered,
    Succeeded,
    Failed,
    Expired,
    Cancelled,
}

public sealed class RemoteCommand
{
    public Guid Id { get; set; }
    public Guid FamilyId { get; set; }
    public Guid DesktopDeviceId { get; set; }
    public Guid RequestedByDeviceId { get; set; }
    public RemoteCommandKind Kind { get; set; }
    public RemoteCommandStatus Status { get; set; } = RemoteCommandStatus.Pending;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? DeliveredAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public string? ResultCode { get; set; }
    public string? ResultMessage { get; set; }
    public SnapshotMode? SnapshotMode { get; set; }
    public DateTimeOffset? PayloadReadyAtUtc { get; set; }
}
