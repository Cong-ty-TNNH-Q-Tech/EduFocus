using EduFocus.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduFocus.SqliteDataAccess.Configurations;

internal sealed class CloudExecutedCommandConfiguration : IEntityTypeConfiguration<CloudExecutedCommand>
{
    public void Configure(EntityTypeBuilder<CloudExecutedCommand> builder)
    {
        builder.ToTable("CloudExecutedCommands");

        builder.HasKey(x => x.CommandId);
        builder.Property(x => x.CommandId)
            .ValueGeneratedNever()
            .HasColumnType("TEXT(36)");

        builder.Property(x => x.Kind)
            .HasMaxLength(CloudExecutedCommand.MaxKindLength)
            .HasColumnType("TEXT(32)")
            .IsRequired();

        builder.Property(x => x.ResultStatus)
            .HasMaxLength(CloudExecutedCommand.MaxStatusLength)
            .HasColumnType("TEXT(16)")
            .IsRequired();

        builder.Property(x => x.ResultCode)
            .HasMaxLength(CloudExecutedCommand.MaxCodeLength)
            .HasColumnType("TEXT(64)")
            .IsRequired();

        builder.Property(x => x.AppliedAtUtc).IsRequired();
        builder.HasIndex(x => x.AppliedAtUtc)
            .HasDatabaseName("IX_CloudExecutedCommands_AppliedAtUtc");
    }
}
