using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduFocus.Cloud.Data.Configurations;

internal sealed class RemoteCommandConfiguration : IEntityTypeConfiguration<RemoteCommand>
{
    public void Configure(EntityTypeBuilder<RemoteCommand> builder)
    {
        builder.ToTable("Commands", table =>
        {
            table.HasCheckConstraint(
                "CK_Commands_Kind",
                "\"Kind\" IN ('EnableProtection', 'DisableProtection', 'CaptureSnapshot')");
            table.HasCheckConstraint(
                "CK_Commands_SnapshotMode",
                "\"SnapshotMode\" IS NULL OR \"SnapshotMode\" IN ('Screen', 'Webcam', 'Both')");
            table.HasCheckConstraint(
                "CK_Commands_Status",
                "\"Status\" IN ('Pending', 'Delivered', 'Succeeded', 'Failed', 'Expired', 'Cancelled')");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();

        builder.Property(x => x.Kind)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(x => x.Status)
            .HasConversion<string>()
            .HasMaxLength(16)
            .IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.ExpiresAtUtc).IsRequired();
        builder.Property(x => x.ResultCode).HasMaxLength(64);
        builder.Property(x => x.ResultMessage).HasMaxLength(256);
        builder.Property(x => x.SnapshotMode)
            .HasConversion<string>()
            .HasMaxLength(16);

        builder.HasOne<Family>()
            .WithMany()
            .HasForeignKey(x => x.FamilyId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Device>()
            .WithMany()
            .HasForeignKey(x => x.DesktopDeviceId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Device>()
            .WithMany()
            .HasForeignKey(x => x.RequestedByDeviceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.DesktopDeviceId, "UX_Commands_DesktopDeviceId_Active_Protection")
            .IsUnique()
            .HasFilter("\"Kind\" IN ('EnableProtection', 'DisableProtection') AND \"Status\" IN ('Pending', 'Delivered')");
        builder.HasIndex(x => x.DesktopDeviceId, "UX_Commands_DesktopDeviceId_Active_Snapshot")
            .IsUnique()
            .HasFilter("\"Kind\" = 'CaptureSnapshot' AND \"Status\" IN ('Pending', 'Delivered')");
        builder.HasIndex(x => new { x.FamilyId, x.CreatedAtUtc })
            .HasDatabaseName("IX_Commands_FamilyId_CreatedAtUtc");
        builder.HasIndex(x => x.RequestedByDeviceId)
            .HasDatabaseName("IX_Commands_RequestedByDeviceId");
        builder.HasIndex(x => x.CreatedAtUtc)
            .HasDatabaseName("IX_Commands_CreatedAtUtc");
    }
}
