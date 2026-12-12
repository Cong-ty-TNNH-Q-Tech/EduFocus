namespace EduFocus.Cloud.Contracts.Billing;

public sealed record CreateCheckoutRequest(string PlanCode);

public sealed record CheckoutSessionDto(
    Guid TransactionId,
    long OrderCode,
    string PlanCode,
    long AmountVnd,
    string Currency,
    string QrPayload,
    string CheckoutUrl,
    string BankBin,
    string AccountNumber,
    string AccountName,
    string TransferContent,
    DateTimeOffset ExpiresAtUtc,
    bool IsSandbox);

public sealed record PayOsWebhookPayload(
    long OrderCode,
    string ProviderTransactionId,
    long AmountVnd,
    string Status = "PAID",
    DateTimeOffset? PaidAtUtc = null);

public sealed record GooglePlayVerifyRequest(
    string PlanCode,
    string PurchaseToken,
    string OrderId,
    string ObfuscatedAccountId,
    string SignatureBase64);

public sealed record SandboxCompleteCheckoutRequest(long OrderCode);

public sealed record BillingActivationResultDto(
    bool Activated,
    bool Duplicate,
    FamilySubscriptionStatusDto? Subscription);
