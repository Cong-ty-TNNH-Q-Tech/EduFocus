using System.Text.Json;
using EduFocus.Cloud.Api.Billing;
using EduFocus.Cloud.Api.Options;
using EduFocus.Cloud.Contracts.Billing;
using EduFocus.Cloud.Data.Entities;
using Microsoft.Extensions.Options;

namespace EduFocus.Cloud.Tests.Billing;

[Collection("CloudDatabase")]
public sealed class EntitlementEvaluatorTests
{
    [Fact]
    public void Automatic_14_day_trial_transitions_cleanly_through_grace_period_to_expired()
    {
        using var db = TestDatabase.CreateContext();
        var evaluator = new FamilyEntitlementEvaluator(
            db,
            Options.Create(new BillingOptions { TrialDays = 14, GracePeriodHours = 72 }),
            TimeProvider.System);

        var created = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var family = new Family
        {
            Id = Guid.NewGuid(),
            CreatedAtUtc = created,
            TimeZoneId = "Asia/Ho_Chi_Minh",
        };

        // Day 10 -> Trialing with full Pro entitlements
        var trialing = evaluator.Evaluate(family, null, null, null, null, created.AddDays(10));
        Assert.Equal(SubscriptionStatusCode.Trialing, trialing.Status);
        Assert.Equal(SubscriptionPlanCodes.TrialFamily, trialing.PlanCode);
        Assert.Equal(EntitlementCodes.AllPro, trialing.Entitlements);

        // Day 15 (within 72h grace) -> GracePeriod with full Pro entitlements preserved
        var grace = evaluator.Evaluate(family, null, null, null, null, created.AddDays(15));
        Assert.Equal(SubscriptionStatusCode.GracePeriod, grace.Status);
        Assert.Equal(EntitlementCodes.AllPro, grace.Entitlements);

        // Day 18 (past 14d + 72h) -> Expired with empty entitlements
        var expired = evaluator.Evaluate(family, null, null, null, null, created.AddDays(18));
        Assert.Equal(SubscriptionStatusCode.Expired, expired.Status);
        Assert.Equal(SubscriptionPlanCodes.ExpiredUnlicensed, expired.PlanCode);
        Assert.Empty(expired.Entitlements);
    }

    [Fact]
    public void School_voucher_respects_AllowLiveSnapshotFeature_and_school_suspension()
    {
        using var db = TestDatabase.CreateContext();
        var evaluator = new FamilyEntitlementEvaluator(
            db,
            Options.Create(new BillingOptions()),
            TimeProvider.System);

        var now = new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);
        var family = new Family { Id = Guid.NewGuid(), CreatedAtUtc = now.AddDays(-60), TimeZoneId = "Asia/Ho_Chi_Minh" };
        var plan = new SubscriptionPlan
        {
            Code = SubscriptionPlanCodes.B2BSchoolStandard,
            DisplayNameVi = "Gói Tập thể Nhà trường",
            DisplayNameEn = "School Plan",
            BillingCycle = "academic_year",
            MaxDesktopDevices = 2,
            MaxMobileDevices = 2,
            EntitlementsJson = JsonSerializer.Serialize(EntitlementCodes.AllPro),
            IsInstitutional = true,
            IsActive = true,
        };
        var school = new SchoolOrganization
        {
            Id = Guid.NewGuid(),
            SchoolCode = "THPT-CHUYEN-TN",
            SchoolName = "Trường THPT Chuyên Thái Nguyên",
            PlanCode = plan.Code,
            TotalPurchasedSeats = 500,
            ActivatedSeatsCount = 10,
            ContractStartsAtUtc = now.AddMonths(-2),
            ContractExpiresAtUtc = now.AddMonths(8),
            AllowLiveSnapshotFeature = false,
            AdminApiKeyHash = new string('a', 64),
            Status = SchoolOrganizationStatus.Active,
            CreatedAtUtc = now.AddMonths(-2),
            UpdatedAtUtc = now,
        };
        var allocation = new SchoolSeatAllocation
        {
            Id = Guid.NewGuid(),
            SchoolOrganizationId = school.Id,
            SchoolVoucherId = Guid.NewGuid(),
            FamilyId = family.Id,
            ClassLabel = "12A1",
            AllocatedAtUtc = now.AddDays(-3),
            ExpiresAtUtc = school.ContractExpiresAtUtc,
        };
        var sub = new FamilySubscription
        {
            Id = Guid.NewGuid(),
            FamilyId = family.Id,
            PlanCode = plan.Code,
            Source = FamilySubscriptionSource.SchoolVoucher,
            Status = FamilySubscriptionStatus.Active,
            StartedAtUtc = now.AddDays(-3),
            CurrentPeriodEndUtc = school.ContractExpiresAtUtc,
            GraceUntilUtc = school.ContractExpiresAtUtc.AddHours(72),
            SchoolSeatAllocationId = allocation.Id,
            UpdatedAtUtc = now,
        };

        var activeNoSnapshot = evaluator.Evaluate(family, sub, plan, allocation, school, now);
        Assert.Equal(SubscriptionStatusCode.Active, activeNoSnapshot.Status);
        Assert.Equal("Trường THPT Chuyên Thái Nguyên", activeNoSnapshot.SchoolOrganizationName);
        Assert.Equal("12A1", activeNoSnapshot.ClassLabel);
        Assert.Contains(EntitlementCodes.AdvancedAttentionAi, activeNoSnapshot.Entitlements);
        Assert.DoesNotContain(EntitlementCodes.LiveSnapshot, activeNoSnapshot.Entitlements);

        school.Status = SchoolOrganizationStatus.Suspended;
        var suspended = evaluator.Evaluate(family, sub, plan, allocation, school, now);
        Assert.Equal(SubscriptionStatusCode.Expired, suspended.Status);
        Assert.Empty(suspended.Entitlements);
    }
}
