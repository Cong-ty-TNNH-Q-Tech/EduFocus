namespace EduFocus.Ports.DTOs;

public static class DesktopEntitlementCodes
{
    public const string MobileAppAccess = "mobile_app_access";
    public const string RemoteControl = "remote_control";
    public const string AdvancedAttentionAi = "advanced_attention_ai";
    public const string LiveSnapshot = "live_snapshot";
    public const string ExtendedReports = "extended_reports";
}

public enum LocalLicenseState
{
    UnlinkedFree = 0,
    UnlicensedExpired = 1,
    Active = 2,
    GracePeriod = 3,
    TamperedOrInvalid = 4
}

public sealed record VerifiedLicensePayload(
    int Version,
    Guid FamilyId,
    Guid DesktopDeviceId,
    string PlanCode,
    string? SchoolOrganizationName,
    IReadOnlyList<string> Entitlements,
    long IssuedAtUnixSeconds,
    long SubscriptionExpiresUnixSeconds,
    long LeaseExpiresUnixSeconds,
    long GraceExpiresUnixSeconds);

public sealed record VerifiedLicenseTokenResult(
    bool IsValid,
    bool IsInGracePeriod,
    VerifiedLicensePayload? Payload,
    string? ErrorCode = null);

public sealed record CloudLicenseLeaseDto(
    string SignedToken,
    VerifiedLicensePayload Payload,
    DateTimeOffset ServerTimeUtc);

public sealed record LocalLicenseStatusSnapshot(
    LocalLicenseState State,
    string PlanCode,
    string PlanDisplayNameVi,
    string? SchoolOrganizationName,
    IReadOnlyList<string> Entitlements,
    DateTime? IssuedAtUtc,
    DateTime? SubscriptionExpiresAtUtc,
    DateTime? LeaseExpiresAtUtc,
    DateTime? GraceExpiresAtUtc,
    DateTime? LastVerifiedAtUtc,
    string? WarningCode = null)
{
    public bool IsProActive => State is LocalLicenseState.Active or LocalLicenseState.GracePeriod;

    public bool IsInstitutional => !string.IsNullOrWhiteSpace(SchoolOrganizationName)
        || PlanCode.StartsWith("b2b_school", StringComparison.OrdinalIgnoreCase);

    public bool HasEntitlement(string entitlementCode) =>
        IsProActive
        && Entitlements.Contains(entitlementCode, StringComparer.Ordinal);
}
