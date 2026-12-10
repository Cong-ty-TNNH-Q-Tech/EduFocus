namespace EduFocus.Cloud.Data.Entities;

public enum ProtectionStateSource
{
    None,
    Manual,
    Schedule,
    Remote,
}

public sealed class DeviceProtectionState
{
    public Guid FamilyId { get; set; }
    public Guid DeviceId { get; set; }
    public bool Enabled { get; set; }
    public ProtectionStateSource Source { get; set; } = ProtectionStateSource.None;
    public DateTimeOffset? ScheduleOverrideUntilUtc { get; set; }
    public DateTimeOffset ChangedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
