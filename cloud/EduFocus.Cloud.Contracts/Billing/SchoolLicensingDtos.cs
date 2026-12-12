namespace EduFocus.Cloud.Contracts.Billing;

public sealed record CreateSchoolOrgRequest(
    string SchoolCode,
    string SchoolName,
    string? Province,
    string? ContactEmail,
    int TotalPurchasedSeats,
    DateTimeOffset ContractExpiresAtUtc,
    bool AllowLiveSnapshotFeature = true);

public sealed record CreateSchoolOrgResponse(
    Guid SchoolId,
    string SchoolCode,
    string SchoolName,
    int TotalPurchasedSeats,
    DateTimeOffset ContractExpiresAtUtc,
    bool AllowLiveSnapshotFeature,
    string SchoolAdminApiKey);

public sealed record IssueVoucherBatchRequest(
    string Kind,
    int Count,
    string? ClassLabel = null,
    int MaxRedemptionsPerVoucher = 1,
    DateTimeOffset? RedeemExpiresAtUtc = null);

public sealed record IssuedSchoolVoucherDto(
    Guid Id,
    string VoucherCode,
    string Kind,
    string? ClassLabel,
    int MaxRedemptions,
    DateTimeOffset? RedeemExpiresAtUtc);

public sealed record IssueVoucherBatchResponse(
    Guid BatchId,
    Guid SchoolId,
    string SchoolName,
    IReadOnlyList<IssuedSchoolVoucherDto> Vouchers,
    DateTimeOffset IssuedAtUtc);

public sealed record ClassSeatBreakdownDto(
    string ClassLabel,
    int IssuedVouchersCount,
    int ActivatedSeatsCount);

public sealed record SchoolSeatSummaryDto(
    Guid SchoolId,
    string SchoolCode,
    string SchoolName,
    int TotalPurchasedSeats,
    int ActivatedSeatsCount,
    int RemainingSeatsCount,
    DateTimeOffset ContractStartsAtUtc,
    DateTimeOffset ContractExpiresAtUtc,
    bool AllowLiveSnapshotFeature,
    string Status,
    IReadOnlyList<ClassSeatBreakdownDto> ByClass);

public sealed record RedeemVoucherRequest(string VoucherCode);

public sealed record RedeemVoucherResponse(
    bool Redeemed,
    string SchoolName,
    string? ClassLabel,
    DateTimeOffset ExpiresAtUtc,
    FamilySubscriptionStatusDto Subscription);
