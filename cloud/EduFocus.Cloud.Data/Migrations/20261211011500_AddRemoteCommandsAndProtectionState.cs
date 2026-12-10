using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EduFocus.Cloud.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRemoteCommandsAndProtectionState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SyncEvents_Type",
                table: "SyncEvents");

            migrationBuilder.CreateTable(
                name: "Commands",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    FamilyId = table.Column<Guid>(type: "TEXT", nullable: false),
                    DesktopDeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RequestedByDeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    DeliveredAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    CompletedAtUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    ExpiresAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ResultCode = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    ResultMessage = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Commands", x => x.Id);
                    table.CheckConstraint("CK_Commands_Kind", "\"Kind\" IN ('EnableProtection', 'DisableProtection')");
                    table.CheckConstraint("CK_Commands_Status", "\"Status\" IN ('Pending', 'Delivered', 'Succeeded', 'Failed', 'Expired', 'Cancelled')");
                    table.ForeignKey(
                        name: "FK_Commands_Devices_DesktopDeviceId",
                        column: x => x.DesktopDeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Commands_Devices_RequestedByDeviceId",
                        column: x => x.RequestedByDeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Commands_Families_FamilyId",
                        column: x => x.FamilyId,
                        principalTable: "Families",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DeviceProtectionStates",
                columns: table => new
                {
                    FamilyId = table.Column<Guid>(type: "TEXT", nullable: false),
                    DeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Enabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    Source = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    ScheduleOverrideUntilUtc = table.Column<long>(type: "INTEGER", nullable: true),
                    ChangedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceProtectionStates", x => new { x.FamilyId, x.DeviceId });
                    table.CheckConstraint("CK_DeviceProtectionStates_Source", "\"Source\" IN ('None', 'Manual', 'Schedule', 'Remote')");
                    table.ForeignKey(
                        name: "FK_DeviceProtectionStates_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DeviceProtectionStates_Families_FamilyId",
                        column: x => x.FamilyId,
                        principalTable: "Families",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_SyncEvents_Type",
                table: "SyncEvents",
                sql: "\"Type\" IN ('DailySummary', 'AttentionAlert', 'ProtectionOff', 'SecurityAlert', 'BlockedAttempt', 'ActivityEvent', 'SessionActivityReport', 'ProtectionState')");

            migrationBuilder.CreateIndex(
                name: "IX_Commands_CreatedAtUtc",
                table: "Commands",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Commands_FamilyId_CreatedAtUtc",
                table: "Commands",
                columns: new[] { "FamilyId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Commands_RequestedByDeviceId",
                table: "Commands",
                column: "RequestedByDeviceId");

            migrationBuilder.CreateIndex(
                name: "UX_Commands_DesktopDeviceId_Active",
                table: "Commands",
                column: "DesktopDeviceId",
                unique: true,
                filter: "\"Status\" IN ('Pending', 'Delivered')");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceProtectionStates_DeviceId",
                table: "DeviceProtectionStates",
                column: "DeviceId");

            migrationBuilder.Sql(
                """
                UPDATE "DeviceTokens"
                SET "Scopes" = CASE
                    WHEN "Scopes" = '' THEN 'control'
                    ELSE "Scopes" || ',control'
                END
                WHERE "RevokedAtUtc" IS NULL
                  AND (',' || "Scopes" || ',') NOT LIKE '%,control,%';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE "DeviceTokens"
                SET "Scopes" = CASE
                    WHEN "Scopes" = 'control' THEN ''
                    ELSE REPLACE(REPLACE("Scopes", ',control', ''), 'control,', '')
                END
                WHERE (',' || "Scopes" || ',') LIKE '%,control,%';
                """);

            migrationBuilder.DropTable(
                name: "Commands");

            migrationBuilder.DropTable(
                name: "DeviceProtectionStates");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SyncEvents_Type",
                table: "SyncEvents");

            migrationBuilder.Sql(
                "DELETE FROM \"SyncEvents\" WHERE \"Type\" = 'ProtectionState';");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SyncEvents_Type",
                table: "SyncEvents",
                sql: "\"Type\" IN ('DailySummary', 'AttentionAlert', 'ProtectionOff', 'SecurityAlert', 'BlockedAttempt', 'ActivityEvent', 'SessionActivityReport')");
        }
    }
}
