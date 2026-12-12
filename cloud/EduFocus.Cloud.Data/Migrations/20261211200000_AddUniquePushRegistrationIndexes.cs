using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EduFocus.Cloud.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUniquePushRegistrationIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Deduplicate any legacy rows per DeviceId (keeping active & newest) before adding UX_PushRegistrations_DeviceId.
            migrationBuilder.Sql(
                """
                DELETE FROM "PushRegistrations"
                WHERE "Id" NOT IN (
                    SELECT "KeepId" FROM (
                        SELECT "Id" AS "KeepId",
                               ROW_NUMBER() OVER (
                                   PARTITION BY "DeviceId"
                                   ORDER BY CASE WHEN "InvalidatedAtUtc" IS NULL THEN 0 ELSE 1 END,
                                            "UpdatedAtUtc" DESC,
                                            "Id" DESC
                               ) AS "RowNum"
                        FROM "PushRegistrations"
                    )
                    WHERE "RowNum" = 1
                );
                """);

            // Invalidate any duplicate active Endpoint rows before adding UX_PushRegistrations_Endpoint_Active.
            migrationBuilder.Sql(
                """
                UPDATE "PushRegistrations"
                SET "InvalidatedAtUtc" = "UpdatedAtUtc"
                WHERE "InvalidatedAtUtc" IS NULL
                  AND "Id" NOT IN (
                      SELECT "KeepId" FROM (
                          SELECT "Id" AS "KeepId",
                                 ROW_NUMBER() OVER (
                                     PARTITION BY "Endpoint"
                                     ORDER BY "UpdatedAtUtc" DESC, "Id" DESC
                                 ) AS "RowNum"
                          FROM "PushRegistrations"
                          WHERE "InvalidatedAtUtc" IS NULL
                      )
                      WHERE "RowNum" = 1
                  );
                """);

            migrationBuilder.DropIndex(
                name: "IX_PushRegistrations_DeviceId",
                table: "PushRegistrations");

            migrationBuilder.DropIndex(
                name: "IX_PushRegistrations_Endpoint",
                table: "PushRegistrations");

            migrationBuilder.CreateIndex(
                name: "UX_PushRegistrations_DeviceId",
                table: "PushRegistrations",
                column: "DeviceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_PushRegistrations_Endpoint_Active",
                table: "PushRegistrations",
                column: "Endpoint",
                unique: true,
                filter: "\"InvalidatedAtUtc\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_PushRegistrations_DeviceId",
                table: "PushRegistrations");

            migrationBuilder.DropIndex(
                name: "UX_PushRegistrations_Endpoint_Active",
                table: "PushRegistrations");

            migrationBuilder.CreateIndex(
                name: "IX_PushRegistrations_DeviceId",
                table: "PushRegistrations",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_PushRegistrations_Endpoint",
                table: "PushRegistrations",
                column: "Endpoint");
        }
    }
}
