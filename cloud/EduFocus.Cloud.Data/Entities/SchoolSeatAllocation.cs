namespace EduFocus.Cloud.Data.Entities;

public sealed class SchoolSeatAllocation
{
    public Guid Id { get; set; }
    public Guid SchoolOrganizationId { get; set; }
    public Guid SchoolVoucherId { get; set; }
    public Guid FamilyId { get; set; }
    public string? ClassLabel { get; set; }
    public DateTimeOffset AllocatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
}
