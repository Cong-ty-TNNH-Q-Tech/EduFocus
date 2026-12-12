namespace EduFocus.Cloud.Data.Entities;

public enum SessionReportStatus
{
    Completed,
    Aborted,
    Interrupted,
}

public enum SessionReportTrigger
{
    Manual,
    Schedule,
    Recovery,
}

public enum SessionActivityKind
{
    App,
    Website,
}

public sealed class SessionReport
{
    public Guid Id { get; set; }
    public Guid FamilyId { get; set; }
    public Guid DesktopDeviceId { get; set; }
    public Guid SessionId { get; set; }
    public DateOnly LocalDate { get; set; }
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset EndedAtUtc { get; set; }
    public SessionReportStatus Status { get; set; }
    public SessionReportTrigger Trigger { get; set; }
    public int TrackedSeconds { get; set; }
    public int YawnCount { get; set; }
    public int DrowsySeconds { get; set; }
    public int GazeDistractedSeconds { get; set; }
    public bool AppsTruncated { get; set; }
    public bool WebsitesTruncated { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class SessionReportActivity
{
    public Guid Id { get; set; }
    public Guid SessionReportId { get; set; }
    public SessionActivityKind Kind { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Seconds { get; set; }
    public int Ordinal { get; set; }
}
