using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EduFocus.SqliteDataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddGazeAndYawnAttentionMetrics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AllowNoteTakingDownGaze",
                table: "AppSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EnableEyeGazeTracking",
                table: "AppSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "EnableYawnDetection",
                table: "AppSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<double>(
                name: "GazeCalibrationOffsetX",
                table: "AppSettings",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "GazeCalibrationOffsetY",
                table: "AppSettings",
                type: "REAL",
                nullable: false,
                defaultValue: 0.0);

            migrationBuilder.AddColumn<double>(
                name: "GazeOffsetRatio",
                table: "AttentionEvents",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "MeanEar",
                table: "AttentionEvents",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PeakMar",
                table: "AttentionEvents",
                type: "REAL",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReasonCode",
                table: "AttentionEvents",
                type: "TEXT(48)",
                maxLength: 48,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "GazeDistractedSeconds",
                table: "StudySessions",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "YawnCount",
                table: "StudySessions",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AllowNoteTakingDownGaze",
                table: "AppSettings");

            migrationBuilder.DropColumn(
                name: "EnableEyeGazeTracking",
                table: "AppSettings");

            migrationBuilder.DropColumn(
                name: "EnableYawnDetection",
                table: "AppSettings");

            migrationBuilder.DropColumn(
                name: "GazeCalibrationOffsetX",
                table: "AppSettings");

            migrationBuilder.DropColumn(
                name: "GazeCalibrationOffsetY",
                table: "AppSettings");

            migrationBuilder.DropColumn(
                name: "GazeOffsetRatio",
                table: "AttentionEvents");

            migrationBuilder.DropColumn(
                name: "MeanEar",
                table: "AttentionEvents");

            migrationBuilder.DropColumn(
                name: "PeakMar",
                table: "AttentionEvents");

            migrationBuilder.DropColumn(
                name: "ReasonCode",
                table: "AttentionEvents");

            migrationBuilder.DropColumn(
                name: "GazeDistractedSeconds",
                table: "StudySessions");

            migrationBuilder.DropColumn(
                name: "YawnCount",
                table: "StudySessions");
        }
    }
}
