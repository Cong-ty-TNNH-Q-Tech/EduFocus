using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EduFocus.Cloud.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSessionActivityReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SyncEvents_Type",
                table: "SyncEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Notifications_Category",
                table: "Notifications");

            migrationBuilder.AddColumn<Guid>(
                name: "ReferenceId",
                table: "Notifications",
                type: "TEXT(36)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ActivityAlert",
                table: "NotificationPreferences",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "SessionActivityReport",
                table: "NotificationPreferences",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateTable(
                name: "SessionReports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    FamilyId = table.Column<Guid>(type: "TEXT", nullable: false),
                    DesktopDeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SessionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    LocalDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    StartedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    EndedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Trigger = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    TrackedSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                    AppsTruncated = table.Column<bool>(type: "INTEGER", nullable: false),
                    WebsitesTruncated = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionReports", x => x.Id);
                    table.CheckConstraint("CK_SessionReports_Seconds", "\"TrackedSeconds\" >= 0");
                    table.CheckConstraint("CK_SessionReports_Status", "\"Status\" IN ('Completed', 'Aborted', 'Interrupted')");
                    table.CheckConstraint("CK_SessionReports_Trigger", "\"Trigger\" IN ('Manual', 'Schedule', 'Recovery')");
                    table.ForeignKey(
                        name: "FK_SessionReports_Devices_DesktopDeviceId",
                        column: x => x.DesktopDeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SessionReports_Families_FamilyId",
                        column: x => x.FamilyId,
                        principalTable: "Families",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SessionReportActivities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SessionReportId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    Seconds = table.Column<int>(type: "INTEGER", nullable: false),
                    Ordinal = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SessionReportActivities", x => x.Id);
                    table.CheckConstraint("CK_SessionReportActivities_Kind", "\"Kind\" IN ('App', 'Website')");
                    table.CheckConstraint("CK_SessionReportActivities_Seconds", "\"Seconds\" >= 0");
                    table.ForeignKey(
                        name: "FK_SessionReportActivities_SessionReports_SessionReportId",
                        column: x => x.SessionReportId,
                        principalTable: "SessionReports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_SyncEvents_Type",
                table: "SyncEvents",
                sql: "\"Type\" IN ('DailySummary', 'AttentionAlert', 'ProtectionOff', 'SecurityAlert', 'BlockedAttempt', 'ActivityEvent', 'SessionActivityReport')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Notifications_Category",
                table: "Notifications",
                sql: "\"Category\" IN ('DailySummary', 'AttentionAlert', 'ProtectionOff', 'SecurityAlert', 'BlockedAttempt', 'ActivityAlert', 'SessionActivityReport')");

            migrationBuilder.CreateIndex(
                name: "UX_SessionReportActivities_Report_Kind_Name",
                table: "SessionReportActivities",
                columns: new[] { "SessionReportId", "Kind", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SessionReports_DesktopDeviceId",
                table: "SessionReports",
                column: "DesktopDeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_SessionReports_FamilyId_LocalDate",
                table: "SessionReports",
                columns: new[] { "FamilyId", "LocalDate" });

            migrationBuilder.CreateIndex(
                name: "UX_SessionReports_Family_Device_Session",
                table: "SessionReports",
                columns: new[] { "FamilyId", "DesktopDeviceId", "SessionId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SessionReportActivities");

            migrationBuilder.DropTable(
                name: "SessionReports");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SyncEvents_Type",
                table: "SyncEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Notifications_Category",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "ActivityAlert",
                table: "NotificationPreferences");

            migrationBuilder.DropColumn(
                name: "SessionActivityReport",
                table: "NotificationPreferences");

            migrationBuilder.Sql(
                "DELETE FROM \"SyncEvents\" WHERE \"Type\" IN ('ActivityEvent', 'SessionActivityReport');");

            migrationBuilder.Sql(
                "DELETE FROM \"Notifications\" WHERE \"Category\" IN ('ActivityAlert', 'SessionActivityReport');");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SyncEvents_Type",
                table: "SyncEvents",
                sql: "\"Type\" IN ('DailySummary', 'AttentionAlert', 'ProtectionOff', 'SecurityAlert', 'BlockedAttempt')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Notifications_Category",
                table: "Notifications",
                sql: "\"Category\" IN ('DailySummary', 'AttentionAlert', 'ProtectionOff', 'SecurityAlert', 'BlockedAttempt')");
        }
    }
}
