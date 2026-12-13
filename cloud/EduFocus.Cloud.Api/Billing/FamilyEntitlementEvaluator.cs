using System.Text.Json;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Contracts.Json;
using EduFocus.Cloud.Data;
using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Api.Billing;

public interface IFamilyEntitlementEvaluator
{
    Task<FamilySubscriptionStatusDto?> EvaluateFamilyAsync(
        Guid familyId,
        CancellationToken cancellationToken = default);

    FamilySubscriptionStatusDto Evaluate(
        Family family,
        FamilySubscription? subscription,
        SubscriptionPlan? plan,
        SchoolSeatAllocation? seatAllocation,
        SchoolOrganization? schoolOrganization,
        DateTimeOffset nowUtc);

    Task<bool> HasEntitlementAsync(
        Guid familyId,
        string entitlementCode,
        CancellationToken cancellationToken = default);
}

public sealed class FamilyEntitlementEvaluator(
    CloudDbContext db,
    IOptions<BillingOptions> options,
    TimeProvider timeProvider) : IFamilyEntitlementEvaluator
{
    public const string PairingInstallationAnchorAction = "PairingInstallationAnchor";
    public const string TrialInheritedAnchorAction = "TrialInheritedAnchor";

    private readonly BillingOptions _options = options.Value;

    public async Task<FamilySubscriptionStatusDto?> EvaluateFamilyAsync(
        Guid familyId,
        CancellationToken cancellationToken = default)
    {
        var family = await db.Families
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == familyId && f.DeletedAtUtc == null, cancellationToken);
        if (family is null)
        {
            return null;
        }

        var subscription = await db.FamilySubscriptions
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.FamilyId == familyId, cancellationToken);

        if (subscription is null)
        {
            var inheritedTrialStartUtc = await db.CloudAuditLogs
                .AsNoTracking()
                .Where(a => a.FamilyId == familyId && a.Action == TrialInheritedAnchorAction)
                .OrderBy(a => a.CreatedAtUtc)
                .Select(a => (DateTimeOffset?)a.CreatedAtUtc)
                .FirstOrDefaultAsync(cancellationToken);
            var effectiveTrialStartUtc = inheritedTrialStartUtc is { } anchorUtc && anchorUtc < family.CreatedAtUtc
                ? anchorUtc
                : family.CreatedAtUtc;

            return EvaluateAutomaticTrial(family.Id, effectiveTrialStartUtc, timeProvider.GetUtcNow());
        }

        SubscriptionPlan? plan = null;
        SchoolSeatAllocation? allocation = null;
        SchoolOrganization? school = null;

        plan = await db.SubscriptionPlans
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Code == subscription.PlanCode, cancellationToken);

        if (subscription.SchoolSeatAllocationId is { } allocationId)
        {
            allocation = await db.SchoolSeatAllocations
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == allocationId, cancellationToken);
            if (allocation is not null)
            {
                school = await db.SchoolOrganizations
                    .AsNoTracking()
                    .FirstOrDefaultAsync(o => o.Id == allocation.SchoolOrganizationId, cancellationToken);
            }
        }

        return Evaluate(family, subscription, plan, allocation, school, timeProvider.GetUtcNow());
    }

    public async Task<bool> HasEntitlementAsync(
        Guid familyId,
        string entitlementCode,
        CancellationToken cancellationToken = default)
    {
        var status = await EvaluateFamilyAsync(familyId, cancellationToken);
        return status?.Entitlements.Contains(entitlementCode, StringComparer.Ordinal) == true;
    }

    public FamilySubscriptionStatusDto Evaluate(
        Family family,
        FamilySubscription? subscription,
        SubscriptionPlan? plan,
        SchoolSeatAllocation? seatAllocation,
        SchoolOrganization? schoolOrganization,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(family);

        if (subscription is null)
        {
            return EvaluateAutomaticTrial(family.Id, family.CreatedAtUtc, nowUtc);
        }

        var planEntitlements = ParseEntitlements(plan?.EntitlementsJson);
        var maxDesktop = plan?.MaxDesktopDevices ?? 3;
        var maxMobile = plan?.MaxMobileDevices ?? 3;
        var displayNameVi = plan?.DisplayNameVi ?? subscription.PlanCode;
        var source = MapSource(subscription.Source);

        // Institutional school seat overrides: respect school suspension/expiry & AllowLiveSnapshotFeature.
        if (subscription.Source == FamilySubscriptionSource.SchoolVoucher && schoolOrganization is not null)
        {
            if (schoolOrganization.Status == SchoolOrganizationStatus.Suspended)
            {
                return new FamilySubscriptionStatusDto(
                    family.Id,
                    subscription.PlanCode,
                    displayNameVi,
                    SubscriptionStatusCode.Expired,
                    source,
                    subscription.StartedAtUtc,
                    subscription.CurrentPeriodEndUtc,
                    subscription.GraceUntilUtc,
                    schoolOrganization.SchoolName,
                    seatAllocation?.ClassLabel,
                    [],
                    maxDesktop,
                    maxMobile,
                    nowUtc);
            }

            if (!schoolOrganization.AllowLiveSnapshotFeature)
            {
                planEntitlements = planEntitlements
                    .Where(code => !string.Equals(code, EntitlementCodes.LiveSnapshot, StringComparison.Ordinal))
                    .ToArray();
            }
        }

        var periodEnd = subscription.CurrentPeriodEndUtc;
        var graceEnd = subscription.GraceUntilUtc >= periodEnd
            ? subscription.GraceUntilUtc
            : periodEnd.AddHours(_options.GracePeriodHours);

        SubscriptionStatusCode effectiveStatus;
        IReadOnlyList<string> activeEntitlements;

        if (subscription.Status == FamilySubscriptionStatus.Expired)
        {
            effectiveStatus = SubscriptionStatusCode.Expired;
            activeEntitlements = [];
        }
        else if (nowUtc <= periodEnd)
        {
            effectiveStatus = subscription.Status switch
            {
                FamilySubscriptionStatus.Trialing => SubscriptionStatusCode.Trialing,
                FamilySubscriptionStatus.PastDue => SubscriptionStatusCode.PastDue,
                FamilySubscriptionStatus.Cancelled => SubscriptionStatusCode.Cancelled,
                _ => SubscriptionStatusCode.Active,
            };
            activeEntitlements = planEntitlements;
        }
        else if (nowUtc <= graceEnd)
        {
            effectiveStatus = SubscriptionStatusCode.GracePeriod;
            activeEntitlements = planEntitlements;
        }
        else
        {
            effectiveStatus = SubscriptionStatusCode.Expired;
            activeEntitlements = [];
        }

        return new FamilySubscriptionStatusDto(
            family.Id,
            subscription.PlanCode,
            displayNameVi,
            effectiveStatus,
            source,
            subscription.StartedAtUtc,
            periodEnd,
            graceEnd,
            schoolOrganization?.SchoolName,
            seatAllocation?.ClassLabel,
            activeEntitlements,
            maxDesktop,
            maxMobile,
            nowUtc);
    }

    private FamilySubscriptionStatusDto EvaluateAutomaticTrial(
        Guid familyId,
        DateTimeOffset trialStartUtc,
        DateTimeOffset nowUtc)
    {
        if (_options.TrialDays <= 0)
        {
            return new FamilySubscriptionStatusDto(
                familyId,
                SubscriptionPlanCodes.ExpiredUnlicensed,
                "Chưa kích hoạt gói",
                SubscriptionStatusCode.Expired,
                SubscriptionSourceCode.Trial,
                trialStartUtc,
                trialStartUtc,
                trialStartUtc,
                null,
                null,
                [],
                MaxDesktopDevices: 1,
                MaxMobileDevices: 1,
                nowUtc);
        }

        var trialEnd = trialStartUtc.AddDays(_options.TrialDays);
        var graceEnd = trialEnd.AddHours(_options.GracePeriodHours);

        if (nowUtc <= trialEnd)
        {
            return new FamilySubscriptionStatusDto(
                familyId,
                SubscriptionPlanCodes.TrialFamily,
                $"Dùng thử {_options.TrialDays} ngày",
                SubscriptionStatusCode.Trialing,
                SubscriptionSourceCode.Trial,
                trialStartUtc,
                trialEnd,
                graceEnd,
                null,
                null,
                EntitlementCodes.AllPro,
                MaxDesktopDevices: 3,
                MaxMobileDevices: 3,
                nowUtc);
        }

        if (nowUtc <= graceEnd)
        {
            return new FamilySubscriptionStatusDto(
                familyId,
                SubscriptionPlanCodes.TrialFamily,
                $"Dùng thử {_options.TrialDays} ngày (ân hạn)",
                SubscriptionStatusCode.GracePeriod,
                SubscriptionSourceCode.Trial,
                trialStartUtc,
                trialEnd,
                graceEnd,
                null,
                null,
                EntitlementCodes.AllPro,
                MaxDesktopDevices: 3,
                MaxMobileDevices: 3,
                nowUtc);
        }

        return new FamilySubscriptionStatusDto(
            familyId,
            SubscriptionPlanCodes.ExpiredUnlicensed,
            "Hết hạn dùng thử",
            SubscriptionStatusCode.Expired,
            SubscriptionSourceCode.Trial,
            trialStartUtc,
            trialEnd,
            graceEnd,
            null,
            null,
            [],
            MaxDesktopDevices: 1,
            MaxMobileDevices: 1,
            nowUtc);
    }

    public static IReadOnlyList<string> ParseEntitlements(string? entitlementsJson)
    {
        if (string.IsNullOrWhiteSpace(entitlementsJson))
        {
            return EntitlementCodes.AllPro;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<string[]>(entitlementsJson, ApiJson.Options);
            return parsed is { Length: > 0 }
                ? parsed.Where(EntitlementCodes.IsKnown).Distinct(StringComparer.Ordinal).ToArray()
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static SubscriptionSourceCode MapSource(FamilySubscriptionSource source) => source switch
    {
        FamilySubscriptionSource.Trial => SubscriptionSourceCode.Trial,
        FamilySubscriptionSource.VietQrPayOs => SubscriptionSourceCode.VietQrPayOs,
        FamilySubscriptionSource.GooglePlay => SubscriptionSourceCode.GooglePlay,
        FamilySubscriptionSource.SchoolVoucher => SubscriptionSourceCode.SchoolVoucher,
        FamilySubscriptionSource.ManualGrant => SubscriptionSourceCode.ManualGrant,
        _ => SubscriptionSourceCode.Trial,
    };
}
