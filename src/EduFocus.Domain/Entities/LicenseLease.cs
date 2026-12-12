using EduFocus.Domain.Common;

namespace EduFocus.Domain.Entities;

/// <summary>
/// Locally persisted offline Ed25519 license lease bound to the paired family
/// and desktop device (ADR-25 §3.3). Stored inside SQLCipher, with every column
/// cross-checked against the cryptographically signed <see cref="SignedToken"/>
/// before any Pro entitlement is honored.
/// </summary>
public sealed class LicenseLease
{
    public const int MaxPlanCodeLength = 64;
    public const int MaxOrganizationNameLength = 256;
    public const int MaxEntitlementsCsvLength = 512;
    public const int MaxSignedTokenLength = 4096;

    private LicenseLease(
        Guid id,
        Guid familyId,
        Guid desktopDeviceId,
        string planCode,
        string? schoolOrganizationName,
        string entitlementsCsv,
        string signedToken,
        DateTime issuedAtUtc,
        DateTime subscriptionExpiresAtUtc,
        DateTime leaseExpiresAtUtc,
        DateTime graceExpiresAtUtc,
        long verifiedMonotonicTicks,
        DateTime verifiedWallClockUtc,
        DateTime updatedAtUtc)
    {
        Id = id;
        FamilyId = familyId;
        DesktopDeviceId = desktopDeviceId;
        PlanCode = planCode;
        SchoolOrganizationName = schoolOrganizationName;
        EntitlementsCsv = entitlementsCsv;
        SignedToken = signedToken;
        IssuedAtUtc = issuedAtUtc;
        SubscriptionExpiresAtUtc = subscriptionExpiresAtUtc;
        LeaseExpiresAtUtc = leaseExpiresAtUtc;
        GraceExpiresAtUtc = graceExpiresAtUtc;
        VerifiedMonotonicTicks = verifiedMonotonicTicks;
        VerifiedWallClockUtc = verifiedWallClockUtc;
        UpdatedAtUtc = updatedAtUtc;
    }

    public Guid Id { get; }

    public Guid FamilyId { get; private set; }

    public Guid DesktopDeviceId { get; private set; }

    public string PlanCode { get; private set; }

    public string? SchoolOrganizationName { get; private set; }

    public string EntitlementsCsv { get; private set; }

    public string SignedToken { get; private set; }

    public DateTime IssuedAtUtc { get; private set; }

    public DateTime SubscriptionExpiresAtUtc { get; private set; }

    public DateTime LeaseExpiresAtUtc { get; private set; }

    public DateTime GraceExpiresAtUtc { get; private set; }

    public long VerifiedMonotonicTicks { get; private set; }

    public DateTime VerifiedWallClockUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public static LicenseLease Create(
        Guid familyId,
        Guid desktopDeviceId,
        string planCode,
        string? schoolOrganizationName,
        IEnumerable<string> entitlements,
        string signedToken,
        DateTime issuedAtUtc,
        DateTime subscriptionExpiresAtUtc,
        DateTime leaseExpiresAtUtc,
        DateTime graceExpiresAtUtc,
        long verifiedMonotonicTicks,
        DateTime verifiedWallClockUtc,
        DateTime updatedAtUtc,
        Guid? id = null)
    {
        ValidateInputs(
            familyId,
            desktopDeviceId,
            planCode,
            schoolOrganizationName,
            signedToken,
            issuedAtUtc,
            subscriptionExpiresAtUtc,
            leaseExpiresAtUtc,
            graceExpiresAtUtc,
            verifiedMonotonicTicks,
            verifiedWallClockUtc,
            updatedAtUtc,
            out var normalizedPlan,
            out var normalizedOrg,
            out var normalizedToken);

        var csv = NormalizeEntitlementsCsv(entitlements);
        var resolvedId = id is { } candidate && candidate != Guid.Empty ? candidate : Guid.NewGuid();

        return new LicenseLease(
            resolvedId,
            familyId,
            desktopDeviceId,
            normalizedPlan,
            normalizedOrg,
            csv,
            normalizedToken,
            issuedAtUtc,
            subscriptionExpiresAtUtc,
            leaseExpiresAtUtc,
            graceExpiresAtUtc,
            verifiedMonotonicTicks,
            verifiedWallClockUtc,
            updatedAtUtc);
    }

    public IReadOnlyList<string> ParseEntitlements() =>
        ParseEntitlementsCsv(EntitlementsCsv);

    public static string NormalizeEntitlementsCsv(IEnumerable<string>? entitlements)
    {
        if (entitlements is null)
            return string.Empty;

        var items = entitlements
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => code.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToArray();

        var csv = string.Join(',', items);
        Guard.MaxLength(csv, MaxEntitlementsCsvLength, nameof(entitlements));
        return csv;
    }

    public static IReadOnlyList<string> ParseEntitlementsCsv(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
            return [];

        return csv
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(code => code, StringComparer.Ordinal)
            .ToArray();
    }

    public LicenseLease WithVerifiedClock(long monotonicTicks, DateTime wallClockUtc, DateTime updatedAtUtc)
    {
        if (monotonicTicks < 0)
            throw new ArgumentOutOfRangeException(nameof(monotonicTicks), "Monotonic ticks must be non-negative.");

        Guard.Utc(wallClockUtc, nameof(wallClockUtc));
        Guard.Utc(updatedAtUtc, nameof(updatedAtUtc));

        var highWaterWallClock = wallClockUtc > VerifiedWallClockUtc ? wallClockUtc : VerifiedWallClockUtc;
        var resolvedUpdated = updatedAtUtc > UpdatedAtUtc ? updatedAtUtc : UpdatedAtUtc;

        return new LicenseLease(
            Id,
            FamilyId,
            DesktopDeviceId,
            PlanCode,
            SchoolOrganizationName,
            EntitlementsCsv,
            SignedToken,
            IssuedAtUtc,
            SubscriptionExpiresAtUtc,
            LeaseExpiresAtUtc,
            GraceExpiresAtUtc,
            monotonicTicks,
            highWaterWallClock,
            resolvedUpdated);
    }

    private static void ValidateInputs(
        Guid familyId,
        Guid desktopDeviceId,
        string planCode,
        string? schoolOrganizationName,
        string signedToken,
        DateTime issuedAtUtc,
        DateTime subscriptionExpiresAtUtc,
        DateTime leaseExpiresAtUtc,
        DateTime graceExpiresAtUtc,
        long verifiedMonotonicTicks,
        DateTime verifiedWallClockUtc,
        DateTime updatedAtUtc,
        out string normalizedPlan,
        out string? normalizedOrg,
        out string normalizedToken)
    {
        if (familyId == Guid.Empty)
            throw new ArgumentException("FamilyId is required.", nameof(familyId));
        if (desktopDeviceId == Guid.Empty)
            throw new ArgumentException("DesktopDeviceId is required.", nameof(desktopDeviceId));

        Guard.NotNullOrWhiteSpace(planCode, nameof(planCode));
        normalizedPlan = planCode.Trim();
        Guard.MaxLength(normalizedPlan, MaxPlanCodeLength, nameof(planCode));

        normalizedOrg = string.IsNullOrWhiteSpace(schoolOrganizationName)
            ? null
            : schoolOrganizationName.Trim();
        if (normalizedOrg is not null)
            Guard.MaxLength(normalizedOrg, MaxOrganizationNameLength, nameof(schoolOrganizationName));

        Guard.NotNullOrWhiteSpace(signedToken, nameof(signedToken));
        normalizedToken = signedToken.Trim();
        Guard.MaxLength(normalizedToken, MaxSignedTokenLength, nameof(signedToken));

        if (verifiedMonotonicTicks < 0)
            throw new ArgumentOutOfRangeException(nameof(verifiedMonotonicTicks), "Monotonic ticks must be non-negative.");

        Guard.Utc(issuedAtUtc, nameof(issuedAtUtc));
        Guard.Utc(subscriptionExpiresAtUtc, nameof(subscriptionExpiresAtUtc));
        Guard.Utc(leaseExpiresAtUtc, nameof(leaseExpiresAtUtc));
        Guard.Utc(graceExpiresAtUtc, nameof(graceExpiresAtUtc));
        Guard.Utc(verifiedWallClockUtc, nameof(verifiedWallClockUtc));
        Guard.Utc(updatedAtUtc, nameof(updatedAtUtc));
    }
}
