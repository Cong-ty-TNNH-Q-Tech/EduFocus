namespace EduFocus.Cloud.Data.Entities;

public enum SchoolVoucherKind
{
    SingleUse,
    ClassPool,
}

public sealed class SchoolVoucher
{
    public Guid Id { get; set; }
    public Guid SchoolOrganizationId { get; set; }
    public Guid BatchId { get; set; }
    public string VoucherCode { get; set; } = string.Empty;
    public string VoucherCodeHash { get; set; } = string.Empty;
    public SchoolVoucherKind Kind { get; set; } = SchoolVoucherKind.SingleUse;
    public string? ClassLabel { get; set; }
    public int MaxRedemptions { get; set; } = 1;
    public int RedeemedCount { get; set; }
    public DateTimeOffset? RedeemExpiresAtUtc { get; set; }
    public DateTimeOffset? RevokedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}
