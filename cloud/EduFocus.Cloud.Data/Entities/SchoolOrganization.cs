namespace EduFocus.Cloud.Data.Entities;

public enum SchoolOrganizationStatus
{
    Active,
    Suspended,
    Expired,
}

public sealed class SchoolOrganization
{
    public Guid Id { get; set; }
    public string SchoolCode { get; set; } = string.Empty;
    public string SchoolName { get; set; } = string.Empty;
    public string? Province { get; set; }
    public string? ContactEmail { get; set; }
    public string PlanCode { get; set; } = string.Empty;
    public int TotalPurchasedSeats { get; set; }
    public int ActivatedSeatsCount { get; set; }
    public DateTimeOffset ContractStartsAtUtc { get; set; }
    public DateTimeOffset ContractExpiresAtUtc { get; set; }
    public bool AllowLiveSnapshotFeature { get; set; } = true;
    public string AdminApiKeyHash { get; set; } = string.Empty;
    public SchoolOrganizationStatus Status { get; set; } = SchoolOrganizationStatus.Active;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
