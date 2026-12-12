using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EduFocus.SqliteDataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddSnapshotConsentAndTrustedKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ScreenSnapshotConsentAtUtc",
                table: "CloudLink",
                type: "TEXT(28)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SnapshotConsentVersion",
                table: "CloudLink",
                type: "TEXT(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WebcamSnapshotConsentAtUtc",
                table: "CloudLink",
                type: "TEXT(28)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CloudTrustedDevices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT(36)", nullable: false),
                    DeviceId = table.Column<Guid>(type: "TEXT(36)", nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT(128)", maxLength: 128, nullable: false),
                    Platform = table.Column<string>(type: "TEXT(32)", maxLength: 32, nullable: false),
                    SnapshotPublicKeyBase64 = table.Column<string>(type: "TEXT(64)", maxLength: 64, nullable: false),
                    KeyFingerprintSha256 = table.Column<string>(type: "TEXT(64)", maxLength: 64, nullable: false),
                    PinnedAtUtc = table.Column<string>(type: "TEXT(28)", nullable: false),
                    ApprovedByParentAtUtc = table.Column<string>(type: "TEXT(28)", nullable: true),
                    RevokedAtUtc = table.Column<string>(type: "TEXT(28)", nullable: true),
                    UpdatedAtUtc = table.Column<string>(type: "TEXT(28)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CloudTrustedDevices", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "UX_CloudTrustedDevices_DeviceId",
                table: "CloudTrustedDevices",
                column: "DeviceId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CloudTrustedDevices");

            migrationBuilder.DropColumn(
                name: "WebcamSnapshotConsentAtUtc",
                table: "CloudLink");

            migrationBuilder.DropColumn(
                name: "SnapshotConsentVersion",
                table: "CloudLink");

            migrationBuilder.DropColumn(
                name: "ScreenSnapshotConsentAtUtc",
                table: "CloudLink");
        }
    }
}
