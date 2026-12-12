using EduFocus.Domain.Entities;
using EduFocus.Ports.DTOs;
using EduFocus.SqliteDataAccess.Repositories;
using EduFocus.SqliteDataAccess.Tests.TestSupport;
using FluentAssertions;

namespace EduFocus.SqliteDataAccess.Tests.Repositories;

public sealed class LicenseLeaseRepositoryTests
{
    [Fact]
    public async Task Upsert_and_clear_persist_singleton_offline_license_lease()
    {
        await using var db = new TempDatabase();
        await db.CreateInitializer().InitializeAsync();

        var repository = new SqliteLicenseLeaseRepository(db.ContextFactory);
        var now = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
        var familyId = Guid.NewGuid();
        var desktopId = Guid.NewGuid();

        var first = LicenseLease.Create(
            familyId,
            desktopId,
            "b2b_school_standard",
            "Trường THPT Chuyên Thái Nguyên",
            [
                DesktopEntitlementCodes.MobileAppAccess,
                DesktopEntitlementCodes.AdvancedAttentionAi,
                DesktopEntitlementCodes.LiveSnapshot
            ],
            "eflic_v1.payload1.sig1",
            now,
            now.AddDays(365),
            now.AddDays(7),
            now.AddDays(10),
            verifiedMonotonicTicks: TimeSpan.FromMinutes(15).Ticks,
            verifiedWallClockUtc: now,
            updatedAtUtc: now);

        await repository.UpsertAsync(first);

        var loaded = await repository.GetAsync();
        loaded.Should().NotBeNull();
        loaded!.FamilyId.Should().Be(familyId);
        loaded.DesktopDeviceId.Should().Be(desktopId);
        loaded.PlanCode.Should().Be("b2b_school_standard");
        loaded.SchoolOrganizationName.Should().Be("Trường THPT Chuyên Thái Nguyên");
        loaded.ParseEntitlements().Should().BeEquivalentTo(
            [
                DesktopEntitlementCodes.AdvancedAttentionAi,
                DesktopEntitlementCodes.LiveSnapshot,
                DesktopEntitlementCodes.MobileAppAccess
            ]);
        loaded.SignedToken.Should().Be("eflic_v1.payload1.sig1");

        var replacement = LicenseLease.Create(
            familyId,
            desktopId,
            "b2c_family_yearly",
            null,
            [DesktopEntitlementCodes.AdvancedAttentionAi],
            "eflic_v1.payload2.sig2",
            now.AddHours(1),
            now.AddDays(365),
            now.AddDays(8),
            now.AddDays(11),
            verifiedMonotonicTicks: TimeSpan.FromMinutes(75).Ticks,
            verifiedWallClockUtc: now.AddHours(1),
            updatedAtUtc: now.AddHours(1));

        await repository.UpsertAsync(replacement);

        var afterReplace = await repository.GetAsync();
        afterReplace.Should().NotBeNull();
        afterReplace!.PlanCode.Should().Be("b2c_family_yearly");
        afterReplace.SchoolOrganizationName.Should().BeNull();
        afterReplace.SignedToken.Should().Be("eflic_v1.payload2.sig2");

        await repository.ClearAsync();
        (await repository.GetAsync()).Should().BeNull();
    }
}
