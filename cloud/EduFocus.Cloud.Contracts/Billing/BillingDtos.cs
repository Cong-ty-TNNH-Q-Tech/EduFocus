using System.Text.Json.Serialization;

namespace EduFocus.Cloud.Contracts.Billing;

[JsonConverter(typeof(JsonStringEnumConverter<SubscriptionStatusCode>))]
public enum SubscriptionStatusCode
{
    [JsonStringEnumMemberName("trialing")]
    Trialing,

    [JsonStringEnumMemberName("active")]
    Active,

    [JsonStringEnumMemberName("past_due")]
    PastDue,

    [JsonStringEnumMemberName("grace_period")]
    GracePeriod,

    [JsonStringEnumMemberName("expired")]
    Expired,

    [JsonStringEnumMemberName("cancelled")]
    Cancelled,
}

[JsonConverter(typeof(JsonStringEnumConverter<SubscriptionSourceCode>))]
public enum SubscriptionSourceCode
{
    [JsonStringEnumMemberName("trial")]
    Trial,

    [JsonStringEnumMemberName("vietqr_payos")]
    VietQrPayOs,

    [JsonStringEnumMemberName("google_play")]
    GooglePlay,

    [JsonStringEnumMemberName("school_voucher")]
    SchoolVoucher,

    [JsonStringEnumMemberName("manual_grant")]
    ManualGrant,
}

public sealed record SubscriptionPlanDto(
    string Code,
    string DisplayNameVi,
    string DisplayNameEn,
    string BillingCycle,
    long PriceVnd,
    string Currency,
    int MaxDesktopDevices,
    int MaxMobileDevices,
    IReadOnlyList<string> Entitlements,
    bool IsInstitutional);

public sealed record SubscriptionPlansResponseDto(
    IReadOnlyList<SubscriptionPlanDto> Plans,
    DateTimeOffset ServerTimeUtc);

public sealed record FamilySubscriptionStatusDto(
    Guid FamilyId,
    string PlanCode,
    string PlanDisplayNameVi,
    SubscriptionStatusCode Status,
    SubscriptionSourceCode Source,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? CurrentPeriodEndUtc,
    DateTimeOffset? GraceUntilUtc,
    string? SchoolOrganizationName,
    string? ClassLabel,
    IReadOnlyList<string> Entitlements,
    int MaxDesktopDevices,
    int MaxMobileDevices,
    DateTimeOffset EvaluatedAtUtc);

public sealed record LicenseLeasePayloadDto(
    [property: JsonPropertyName("ver")] int Version,
    [property: JsonPropertyName("fam")] Guid FamilyId,
    [property: JsonPropertyName("dev")] Guid DesktopDeviceId,
    [property: JsonPropertyName("plan")] string PlanCode,
    [property: JsonPropertyName("org")] string? SchoolOrganizationName,
    [property: JsonPropertyName("ent")] IReadOnlyList<string> Entitlements,
    [property: JsonPropertyName("iat")] long IssuedAtUnixSeconds,
    [property: JsonPropertyName("subExp")] long SubscriptionExpiresUnixSeconds,
    [property: JsonPropertyName("leaseExp")] long LeaseExpiresUnixSeconds,
    [property: JsonPropertyName("graceExp")] long GraceExpiresUnixSeconds);

public sealed record LicenseLeaseResponseDto(
    string SignedToken,
    LicenseLeasePayloadDto Payload,
    string PublicKeyBase64,
    DateTimeOffset ServerTimeUtc);
