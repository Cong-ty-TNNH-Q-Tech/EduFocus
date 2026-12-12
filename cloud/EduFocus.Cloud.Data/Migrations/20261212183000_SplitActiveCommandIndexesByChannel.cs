using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EduFocus.Cloud.Data.Migrations
{
    /// <inheritdoc />
    public partial class SplitActiveCommandIndexesByChannel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Commands_DesktopDeviceId_Active",
                table: "Commands");

            migrationBuilder.CreateIndex(
                name: "UX_Commands_DesktopDeviceId_Active_Protection",
                table: "Commands",
                column: "DesktopDeviceId",
                unique: true,
                filter: "\"Kind\" IN ('EnableProtection', 'DisableProtection') AND \"Status\" IN ('Pending', 'Delivered')");

            migrationBuilder.CreateIndex(
                name: "UX_Commands_DesktopDeviceId_Active_Snapshot",
                table: "Commands",
                column: "DesktopDeviceId",
                unique: true,
                filter: "\"Kind\" = 'CaptureSnapshot' AND \"Status\" IN ('Pending', 'Delivered')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Cancel older active commands if both channels happen to have an active row during rollback.
            migrationBuilder.Sql(
                """
                UPDATE "Commands"
                SET "Status" = 'Cancelled',
                    "CompletedAtUtc" = "CreatedAtUtc",
                    "ResultCode" = COALESCE("ResultCode", 'rollback_cancelled')
                WHERE "Status" IN ('Pending', 'Delivered')
                  AND "Id" NOT IN (
                      SELECT "KeepId" FROM (
                          SELECT "Id" AS "KeepId",
                                 ROW_NUMBER() OVER (
                                     PARTITION BY "DesktopDeviceId"
                                     ORDER BY "CreatedAtUtc" DESC, "Id" DESC
                                 ) AS "RowNum"
                          FROM "Commands"
                          WHERE "Status" IN ('Pending', 'Delivered')
                      )
                      WHERE "RowNum" = 1
                  );
                """);

            migrationBuilder.DropIndex(
                name: "UX_Commands_DesktopDeviceId_Active_Protection",
                table: "Commands");

            migrationBuilder.DropIndex(
                name: "UX_Commands_DesktopDeviceId_Active_Snapshot",
                table: "Commands");

            migrationBuilder.CreateIndex(
                name: "UX_Commands_DesktopDeviceId_Active",
                table: "Commands",
                column: "DesktopDeviceId",
                unique: true,
                filter: "\"Status\" IN ('Pending', 'Delivered')");
        }
    }
}
