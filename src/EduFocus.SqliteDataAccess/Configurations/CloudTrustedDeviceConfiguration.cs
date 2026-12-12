using EduFocus.Domain.Entities;
using EduFocus.SqliteDataAccess.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduFocus.SqliteDataAccess.Configurations;

internal sealed class CloudTrustedDeviceConfiguration : IEntityTypeConfiguration<CloudTrustedDevice>
{
    public void Configure(EntityTypeBuilder<CloudTrustedDevice> builder)
    {
        builder.ToTable("CloudTrustedDevices");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id)
            .ValueGeneratedNever()
            .HasColumnType("TEXT(36)");

        builder.Property(x => x.DeviceId)
            .HasColumnType("TEXT(36)")
            .IsRequired();

        builder.Property(x => x.DisplayName)
            .HasMaxLength(CloudTrustedDevice.MaxDisplayNameLength)
            .HasColumnType("TEXT(128)")
            .IsRequired();

        builder.Property(x => x.Platform)
            .HasMaxLength(CloudTrustedDevice.MaxPlatformLength)
            .HasColumnType("TEXT(32)")
            .IsRequired();

        builder.Property(x => x.SnapshotPublicKeyBase64)
            .HasMaxLength(CloudTrustedDevice.MaxPublicKeyBase64Length)
            .HasColumnType("TEXT(64)")
            .IsRequired();

        builder.Property(x => x.KeyFingerprintSha256)
            .HasMaxLength(CloudTrustedDevice.MaxFingerprintLength)
            .HasColumnType("TEXT(64)")
            .IsRequired();

        builder.Property(x => x.PinnedAtUtc).IsRequired();

        builder.Property(x => x.ApprovedByParentAtUtc)
            .HasConversion<NullableUtcDateTimeConverter>()
            .HasColumnType("TEXT(28)");

        builder.Property(x => x.RevokedAtUtc)
            .HasConversion<NullableUtcDateTimeConverter>()
            .HasColumnType("TEXT(28)");

        builder.Property(x => x.UpdatedAtUtc).IsRequired();

        builder.HasIndex(x => x.DeviceId)
            .IsUnique()
            .HasDatabaseName("UX_CloudTrustedDevices_DeviceId");
    }
}
