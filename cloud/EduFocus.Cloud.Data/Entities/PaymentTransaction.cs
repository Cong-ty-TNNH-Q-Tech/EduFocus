namespace EduFocus.Cloud.Data.Entities;

public enum PaymentProviderKind
{
    PayOs,
    GooglePlay,
    Sandbox,
}

public enum PaymentTransactionStatus
{
    Pending,
    Paid,
    Failed,
    Refunded,
}

public sealed class PaymentTransaction
{
    public Guid Id { get; set; }
    public Guid? FamilyId { get; set; }
    public PaymentProviderKind Provider { get; set; }
    public string? ProviderTransactionId { get; set; }
    public long OrderCode { get; set; }
    public string PlanCode { get; set; } = string.Empty;
    public long AmountVnd { get; set; }
    public string Currency { get; set; } = "VND";
    public PaymentTransactionStatus Status { get; set; } = PaymentTransactionStatus.Pending;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? PaidAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public string? RawWebhookHashSha256 { get; set; }
}
