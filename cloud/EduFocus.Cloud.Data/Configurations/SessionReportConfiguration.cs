using EduFocus.Cloud.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EduFocus.Cloud.Data.Configurations;

internal sealed class SessionReportConfiguration : IEntityTypeConfiguration<SessionReport>
{
    public void Configure(EntityTypeBuilder<SessionReport> builder)
    {
        builder.ToTable("SessionReports", table =>
        {
            table.HasCheckConstraint(
                "CK_SessionReports_Status",
                "\"Status\" IN ('Completed', 'Aborted', 'Interrupted')");
            table.HasCheckConstraint(
                "CK_SessionReports_Trigger",
                "\"Trigger\" IN ('Manual', 'Schedule', 'Recovery')");
            table.HasCheckConstraint(
                "CK_SessionReports_Seconds",
                "\"TrackedSeconds\" >= 0 AND \"YawnCount\" >= 0 AND \"DrowsySeconds\" >= 0 AND \"GazeDistractedSeconds\" >= 0");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.YawnCount).HasDefaultValue(0);
        builder.Property(x => x.DrowsySeconds).HasDefaultValue(0);
        builder.Property(x => x.GazeDistractedSeconds).HasDefaultValue(0);

        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.Trigger).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.StartedAtUtc).IsRequired();
        builder.Property(x => x.EndedAtUtc).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.Property(x => x.UpdatedAtUtc).IsRequired();

        builder.HasOne<Family>()
            .WithMany()
            .HasForeignKey(x => x.FamilyId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Device>()
            .WithMany()
            .HasForeignKey(x => x.DesktopDeviceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.FamilyId, x.DesktopDeviceId, x.SessionId })
            .IsUnique()
            .HasDatabaseName("UX_SessionReports_Family_Device_Session");
        builder.HasIndex(x => new { x.FamilyId, x.LocalDate })
            .HasDatabaseName("IX_SessionReports_FamilyId_LocalDate");
    }
}

internal sealed class SessionReportActivityConfiguration : IEntityTypeConfiguration<SessionReportActivity>
{
    public void Configure(EntityTypeBuilder<SessionReportActivity> builder)
    {
        builder.ToTable("SessionReportActivities", table =>
        {
            table.HasCheckConstraint(
                "CK_SessionReportActivities_Kind",
                "\"Kind\" IN ('App', 'Website')");
            table.HasCheckConstraint(
                "CK_SessionReportActivities_Seconds",
                "\"Seconds\" >= 0");
        });

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(128).IsRequired();
        builder.Property(x => x.Seconds).IsRequired();
        builder.Property(x => x.Ordinal).IsRequired();

        builder.HasOne<SessionReport>()
            .WithMany()
            .HasForeignKey(x => x.SessionReportId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.SessionReportId, x.Kind, x.Name })
            .IsUnique()
            .HasDatabaseName("UX_SessionReportActivities_Report_Kind_Name");
    }
}
