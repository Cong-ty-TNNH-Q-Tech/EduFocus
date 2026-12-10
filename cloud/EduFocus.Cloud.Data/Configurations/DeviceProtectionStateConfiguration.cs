using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduFocus.Cloud.Data.Configurations;

internal sealed class DeviceProtectionStateConfiguration : IEntityTypeConfiguration<DeviceProtectionState>
{
    public void Configure(EntityTypeBuilder<DeviceProtectionState> builder)
    {
        builder.ToTable("DeviceProtectionStates", table =>
        {
            table.HasCheckConstraint(
                "CK_DeviceProtectionStates_Source",
                "\"Source\" IN ('None', 'Manual', 'Schedule', 'Remote')");
        });

        builder.HasKey(x => new { x.FamilyId, x.DeviceId });

        builder.Property(x => x.Enabled).IsRequired();
        builder.Property(x => x.Source)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(x => x.ChangedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();

        builder.HasOne<Family>()
            .WithMany()
            .HasForeignKey(x => x.FamilyId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Device>()
            .WithMany()
            .HasForeignKey(x => x.DeviceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.DeviceId)
            .HasDatabaseName("IX_DeviceProtectionStates_DeviceId");
    }
}
