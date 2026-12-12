using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduFocus.Cloud.Data.Configurations;

internal sealed class SubscriptionPlanConfiguration : IEntityTypeConfiguration<SubscriptionPlan>
{
    public void Configure(EntityTypeBuilder<SubscriptionPlan> builder)
    {
        builder.ToTable("SubscriptionPlans", table =>
        {
            table.HasCheckConstraint(
                "CK_SubscriptionPlans_PriceAndLimits",
                "\"PriceVnd\" >= 0 AND \"MaxDesktopDevices\" >= 1 AND \"MaxMobileDevices\" >= 1");
        });

        builder.HasKey(x => x.Code);
        builder.Property(x => x.Code).HasMaxLength(48).ValueGeneratedNever();
        builder.Property(x => x.DisplayNameVi).HasMaxLength(128).IsRequired();
        builder.Property(x => x.DisplayNameEn).HasMaxLength(128).IsRequired();
        builder.Property(x => x.BillingCycle).HasMaxLength(24).IsRequired();
        builder.Property(x => x.Currency).HasMaxLength(8).IsRequired();
        builder.Property(x => x.EntitlementsJson).HasMaxLength(512).IsRequired();
    }
}

internal sealed class FamilySubscriptionConfiguration : IEntityTypeConfiguration<FamilySubscription>
{
    public void Configure(EntityTypeBuilder<FamilySubscription> builder)
    {
        builder.ToTable("FamilySubscriptions", table =>
        {
            table.HasCheckConstraint(
                "CK_FamilySubscriptions_Source",
                "\"Source\" IN ('Trial', 'VietQrPayOs', 'GooglePlay', 'SchoolVoucher', 'ManualGrant')");
            table.HasCheckConstraint(
                "CK_FamilySubscriptions_Status",
                "\"Status\" IN ('Trialing', 'Active', 'PastDue', 'GracePeriod', 'Expired', 'Cancelled')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.PlanCode).HasMaxLength(48).IsRequired();
        builder.Property(x => x.Source).HasConversion<string>().HasMaxLength(24).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(24).IsRequired();
        builder.Property(x => x.ExternalSubscriptionRef).HasMaxLength(128);
        builder.Property(x => x.StartedAtUtc).IsRequired();
        builder.Property(x => x.CurrentPeriodEndUtc).IsRequired();
        builder.Property(x => x.GraceUntilUtc).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();

        builder.HasOne<Family>()
            .WithMany()
            .HasForeignKey(x => x.FamilyId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<SubscriptionPlan>()
            .WithMany()
            .HasForeignKey(x => x.PlanCode)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<SchoolSeatAllocation>()
            .WithMany()
            .HasForeignKey(x => x.SchoolSeatAllocationId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => x.FamilyId)
            .IsUnique()
            .HasDatabaseName("UX_FamilySubscriptions_FamilyId");
    }
}

internal sealed class PaymentTransactionConfiguration : IEntityTypeConfiguration<PaymentTransaction>
{
    public void Configure(EntityTypeBuilder<PaymentTransaction> builder)
    {
        builder.ToTable("PaymentTransactions", table =>
        {
            table.HasCheckConstraint(
                "CK_PaymentTransactions_Provider",
                "\"Provider\" IN ('PayOs', 'GooglePlay', 'Sandbox')");
            table.HasCheckConstraint(
                "CK_PaymentTransactions_Status",
                "\"Status\" IN ('Pending', 'Paid', 'Failed', 'Refunded')");
            table.HasCheckConstraint(
                "CK_PaymentTransactions_Amount",
                "\"AmountVnd\" >= 0 AND \"OrderCode\" > 0");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Provider).HasConversion<string>().HasMaxLength(24).IsRequired();
        builder.Property(x => x.ProviderTransactionId).HasMaxLength(128);
        builder.Property(x => x.PlanCode).HasMaxLength(48).IsRequired();
        builder.Property(x => x.Currency).HasMaxLength(8).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.RawWebhookHashSha256).HasMaxLength(64);
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.ExpiresAtUtc).IsRequired();

        // Accounting ledger rows survive Family deletion with FamilyId anonymized to NULL.
        builder.HasOne<Family>()
            .WithMany()
            .HasForeignKey(x => x.FamilyId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(x => x.OrderCode)
            .IsUnique()
            .HasDatabaseName("UX_PaymentTransactions_OrderCode");
        builder.HasIndex(x => new { x.Provider, x.ProviderTransactionId })
            .IsUnique()
            .HasFilter("\"ProviderTransactionId\" IS NOT NULL")
            .HasDatabaseName("UX_PaymentTransactions_Provider_TxId");
        builder.HasIndex(x => x.FamilyId)
            .HasDatabaseName("IX_PaymentTransactions_FamilyId");
    }
}

internal sealed class SchoolOrganizationConfiguration : IEntityTypeConfiguration<SchoolOrganization>
{
    public void Configure(EntityTypeBuilder<SchoolOrganization> builder)
    {
        builder.ToTable("SchoolOrganizations", table =>
        {
            table.HasCheckConstraint(
                "CK_SchoolOrganizations_Seats",
                "\"TotalPurchasedSeats\" >= 1 AND \"ActivatedSeatsCount\" >= 0 AND \"ActivatedSeatsCount\" <= \"TotalPurchasedSeats\"");
            table.HasCheckConstraint(
                "CK_SchoolOrganizations_Status",
                "\"Status\" IN ('Active', 'Suspended', 'Expired')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.SchoolCode).HasMaxLength(48).IsRequired();
        builder.Property(x => x.SchoolName).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Province).HasMaxLength(64);
        builder.Property(x => x.ContactEmail).HasMaxLength(160);
        builder.Property(x => x.PlanCode).HasMaxLength(48).IsRequired();
        builder.Property(x => x.AdminApiKeyHash).HasColumnType("char(64)").HasMaxLength(64).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.ContractStartsAtUtc).IsRequired();
        builder.Property(x => x.ContractExpiresAtUtc).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();

        builder.HasIndex(x => x.SchoolCode)
            .IsUnique()
            .HasDatabaseName("UX_SchoolOrganizations_SchoolCode");
        builder.HasIndex(x => x.AdminApiKeyHash)
            .IsUnique()
            .HasDatabaseName("UX_SchoolOrganizations_AdminApiKeyHash");
    }
}

internal sealed class SchoolVoucherConfiguration : IEntityTypeConfiguration<SchoolVoucher>
{
    public void Configure(EntityTypeBuilder<SchoolVoucher> builder)
    {
        builder.ToTable("SchoolVouchers", table =>
        {
            table.HasCheckConstraint(
                "CK_SchoolVouchers_Kind",
                "\"Kind\" IN ('SingleUse', 'ClassPool')");
            table.HasCheckConstraint(
                "CK_SchoolVouchers_Counts",
                "\"MaxRedemptions\" >= 1 AND \"RedeemedCount\" >= 0 AND \"RedeemedCount\" <= \"MaxRedemptions\"");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.VoucherCode).HasMaxLength(32).IsRequired();
        builder.Property(x => x.VoucherCodeHash).HasColumnType("char(64)").HasMaxLength(64).IsRequired();
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.ClassLabel).HasMaxLength(32);
        builder.Property(x => x.CreatedAtUtc).IsRequired();

        builder.HasOne<SchoolOrganization>()
            .WithMany()
            .HasForeignKey(x => x.SchoolOrganizationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.VoucherCodeHash)
            .IsUnique()
            .HasDatabaseName("UX_SchoolVouchers_CodeHash");
        builder.HasIndex(x => new { x.SchoolOrganizationId, x.BatchId })
            .HasDatabaseName("IX_SchoolVouchers_Org_Batch");
    }
}

internal sealed class SchoolSeatAllocationConfiguration : IEntityTypeConfiguration<SchoolSeatAllocation>
{
    public void Configure(EntityTypeBuilder<SchoolSeatAllocation> builder)
    {
        builder.ToTable("SchoolSeatAllocations");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.ClassLabel).HasMaxLength(32);
        builder.Property(x => x.AllocatedAtUtc).IsRequired();
        builder.Property(x => x.ExpiresAtUtc).IsRequired();

        builder.HasOne<SchoolOrganization>()
            .WithMany()
            .HasForeignKey(x => x.SchoolOrganizationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<SchoolVoucher>()
            .WithMany()
            .HasForeignKey(x => x.SchoolVoucherId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Family>()
            .WithMany()
            .HasForeignKey(x => x.FamilyId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.SchoolOrganizationId, x.FamilyId })
            .IsUnique()
            .HasDatabaseName("UX_SchoolSeatAllocations_School_Family");
        builder.HasIndex(x => x.FamilyId)
            .HasDatabaseName("IX_SchoolSeatAllocations_FamilyId");
    }
}
