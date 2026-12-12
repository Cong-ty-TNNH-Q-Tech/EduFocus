using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EduFocus.Cloud.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGazeYawnReportColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DailySummaries_NonNegative",
                table: "DailySummaries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SessionReports_Seconds",
                table: "SessionReports");

            migrationBuilder.AddColumn<long>(
                name: "GazeDistractedSeconds",
                table: "DailySummaries",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "YawnCount",
                table: "DailySummaries",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "DrowsySeconds",
                table: "SessionReports",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "GazeDistractedSeconds",
                table: "SessionReports",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "YawnCount",
                table: "SessionReports",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "Notifications",
                type: "TEXT",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_DailySummaries_NonNegative",
                table: "DailySummaries",
                sql: "\"SessionsCount\" >= 0 AND \"ActiveSeconds\" >= 0 AND \"StudySeconds\" >= 0 AND \"IdleSeconds\" >= 0 AND \"OnlineClassSeconds\" >= 0 AND \"MonitoringEligibleSeconds\" >= 0 AND \"MonitoredSeconds\" >= 0 AND \"FocusedSeconds\" >= 0 AND \"DistractedSeconds\" >= 0 AND \"AbsentSeconds\" >= 0 AND \"DrowsySeconds\" >= 0 AND \"YawnCount\" >= 0 AND \"GazeDistractedSeconds\" >= 0 AND \"BlockedAttempts\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SessionReports_Seconds",
                table: "SessionReports",
                sql: "\"TrackedSeconds\" >= 0 AND \"YawnCount\" >= 0 AND \"DrowsySeconds\" >= 0 AND \"GazeDistractedSeconds\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DailySummaries_NonNegative",
                table: "DailySummaries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SessionReports_Seconds",
                table: "SessionReports");

            migrationBuilder.DropColumn(
                name: "GazeDistractedSeconds",
                table: "DailySummaries");

            migrationBuilder.DropColumn(
                name: "YawnCount",
                table: "DailySummaries");

            migrationBuilder.DropColumn(
                name: "DrowsySeconds",
                table: "SessionReports");

            migrationBuilder.DropColumn(
                name: "GazeDistractedSeconds",
                table: "SessionReports");

            migrationBuilder.DropColumn(
                name: "YawnCount",
                table: "SessionReports");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "Notifications");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DailySummaries_NonNegative",
                table: "DailySummaries",
                sql: "\"SessionsCount\" >= 0 AND \"ActiveSeconds\" >= 0 AND \"StudySeconds\" >= 0 AND \"IdleSeconds\" >= 0 AND \"OnlineClassSeconds\" >= 0 AND \"MonitoringEligibleSeconds\" >= 0 AND \"MonitoredSeconds\" >= 0 AND \"FocusedSeconds\" >= 0 AND \"DistractedSeconds\" >= 0 AND \"AbsentSeconds\" >= 0 AND \"DrowsySeconds\" >= 0 AND \"BlockedAttempts\" >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SessionReports_Seconds",
                table: "SessionReports",
                sql: "\"TrackedSeconds\" >= 0");
        }
    }
}
