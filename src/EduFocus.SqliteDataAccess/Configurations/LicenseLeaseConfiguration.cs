using EduFocus.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduFocus.SqliteDataAccess.Configurations;

internal sealed class LicenseLeaseConfiguration : IEntityTypeConfiguration<LicenseLease>
{
    public void Configure(EntityTypeBuilder<LicenseLease> builder)
    {
        builder.ToTable("LicenseLeases", table =>
        {
            table.HasCheckConstraint(
                "CK_LicenseLeases_VerifiedMonotonicTicks",
                "\"VerifiedMonotonicTicks\" >= 0");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .ValueGeneratedNever()
            .HasColumnType("TEXT(36)");

        builder.Property(x => x.FamilyId)
            .HasColumnType("TEXT(36)")
            .IsRequired();

        builder.Property(x => x.DesktopDeviceId)
            .HasColumnType("TEXT(36)")
            .IsRequired();

        builder.Property(x => x.PlanCode)
            .HasMaxLength(LicenseLease.MaxPlanCodeLength)
            .HasColumnType("TEXT(64)")
            .IsRequired();

        builder.Property(x => x.SchoolOrganizationName)
            .HasMaxLength(LicenseLease.MaxOrganizationNameLength)
            .HasColumnType("TEXT(256)");

        builder.Property(x => x.EntitlementsCsv)
            .HasMaxLength(LicenseLease.MaxEntitlementsCsvLength)
            .HasColumnType("TEXT(512)")
            .IsRequired();

        builder.Property(x => x.SignedToken)
            .HasMaxLength(LicenseLease.MaxSignedTokenLength)
            .HasColumnType("TEXT(4096)")
            .IsRequired();

        builder.Property(x => x.IssuedAtUtc).IsRequired();
        builder.Property(x => x.SubscriptionExpiresAtUtc).IsRequired();
        builder.Property(x => x.LeaseExpiresAtUtc).IsRequired();
        builder.Property(x => x.GraceExpiresAtUtc).IsRequired();

        builder.Property(x => x.VerifiedMonotonicTicks)
            .HasColumnType("INTEGER")
            .HasDefaultValue(0L)
            .IsRequired();

        builder.Property(x => x.VerifiedWallClockUtc).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();

        builder.HasIndex(x => x.DesktopDeviceId)
            .IsUnique()
            .HasDatabaseName("UX_LicenseLeases_DesktopDeviceId");
    }
}
