namespace EduFocus.Cloud.Data.Entities;

public enum FamilySubscriptionSource
{
    Trial,
    VietQrPayOs,
    GooglePlay,
    SchoolVoucher,
    ManualGrant,
}

public enum FamilySubscriptionStatus
{
    Trialing,
    Active,
    PastDue,
    GracePeriod,
    Expired,
    Cancelled,
}

public sealed class FamilySubscription
{
    public Guid Id { get; set; }
    public Guid FamilyId { get; set; }
    public string PlanCode { get; set; } = string.Empty;
    public FamilySubscriptionSource Source { get; set; }
    public FamilySubscriptionStatus Status { get; set; }
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset CurrentPeriodEndUtc { get; set; }
    public DateTimeOffset GraceUntilUtc { get; set; }
    public string? ExternalSubscriptionRef { get; set; }
    public Guid? SchoolSeatAllocationId { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
