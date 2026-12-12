using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EduFocus.SqliteDataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddLocalLicenseLease : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LicenseLeases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT(36)", nullable: false),
                    FamilyId = table.Column<Guid>(type: "TEXT(36)", nullable: false),
                    DesktopDeviceId = table.Column<Guid>(type: "TEXT(36)", nullable: false),
                    PlanCode = table.Column<string>(type: "TEXT(64)", maxLength: 64, nullable: false),
                    SchoolOrganizationName = table.Column<string>(type: "TEXT(256)", maxLength: 256, nullable: true),
                    EntitlementsCsv = table.Column<string>(type: "TEXT(512)", maxLength: 512, nullable: false),
                    SignedToken = table.Column<string>(type: "TEXT(4096)", maxLength: 4096, nullable: false),
                    IssuedAtUtc = table.Column<string>(type: "TEXT(28)", nullable: false),
                    SubscriptionExpiresAtUtc = table.Column<string>(type: "TEXT(28)", nullable: false),
                    LeaseExpiresAtUtc = table.Column<string>(type: "TEXT(28)", nullable: false),
                    GraceExpiresAtUtc = table.Column<string>(type: "TEXT(28)", nullable: false),
                    VerifiedMonotonicTicks = table.Column<long>(type: "INTEGER", nullable: false, defaultValue: 0L),
                    VerifiedWallClockUtc = table.Column<string>(type: "TEXT(28)", nullable: false),
                    UpdatedAtUtc = table.Column<string>(type: "TEXT(28)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LicenseLeases", x => x.Id);
                    table.CheckConstraint("CK_LicenseLeases_VerifiedMonotonicTicks", "\"VerifiedMonotonicTicks\" >= 0");
                });

            migrationBuilder.CreateIndex(
                name: "UX_LicenseLeases_DesktopDeviceId",
                table: "LicenseLeases",
                column: "DesktopDeviceId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LicenseLeases");
        }
    }
}
