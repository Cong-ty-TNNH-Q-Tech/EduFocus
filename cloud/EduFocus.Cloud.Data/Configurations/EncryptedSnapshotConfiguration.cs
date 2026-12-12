using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduFocus.Cloud.Data.Configurations;

internal sealed class DeviceSnapshotKeyConfiguration : IEntityTypeConfiguration<DeviceSnapshotKey>
{
    public void Configure(EntityTypeBuilder<DeviceSnapshotKey> builder)
    {
        builder.ToTable("DeviceSnapshotKeys");

        builder.HasKey(x => x.DeviceId);
        builder.Property(x => x.DeviceId).ValueGeneratedNever();

        builder.Property(x => x.PublicKeyBase64)
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();

        builder.HasOne<Device>()
            .WithMany()
            .HasForeignKey(x => x.DeviceId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Family>()
            .WithMany()
            .HasForeignKey(x => x.FamilyId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.FamilyId)
            .HasDatabaseName("IX_DeviceSnapshotKeys_FamilyId");
    }
}

internal sealed class EncryptedSnapshotConfiguration : IEntityTypeConfiguration<EncryptedSnapshot>
{
    public void Configure(EntityTypeBuilder<EncryptedSnapshot> builder)
    {
        builder.ToTable("EncryptedSnapshots", table =>
        {
            table.HasCheckConstraint(
                "CK_EncryptedSnapshots_ByteLength",
                "\"ByteLength\" >= 62 AND \"ByteLength\" <= 524288");
        });

        builder.HasKey(x => x.CommandId);
        builder.Property(x => x.CommandId).ValueGeneratedNever();

        builder.Property(x => x.Ciphertext).IsRequired();
        builder.Property(x => x.ByteLength).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.ExpiresAtUtc).IsRequired();

        builder.HasOne<RemoteCommand>()
            .WithMany()
            .HasForeignKey(x => x.CommandId)
            .OnDelete(DeleteBehavior.Cascade);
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
            .HasForeignKey(x => x.RecipientDeviceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.ExpiresAtUtc)
            .HasDatabaseName("IX_EncryptedSnapshots_ExpiresAtUtc");
        builder.HasIndex(x => x.FamilyId)
            .HasDatabaseName("IX_EncryptedSnapshots_FamilyId");
    }
}
