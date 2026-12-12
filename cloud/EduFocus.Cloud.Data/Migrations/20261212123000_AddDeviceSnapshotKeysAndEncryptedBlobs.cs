using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EduFocus.Cloud.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDeviceSnapshotKeysAndEncryptedBlobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "PayloadReadyAtUtc",
                table: "Commands",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SnapshotMode",
                table: "Commands",
                type: "TEXT",
                maxLength: 16,
                nullable: true);

            migrationBuilder.DropCheckConstraint(
                name: "CK_Commands_Kind",
                table: "Commands");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Commands_Kind",
                table: "Commands",
                sql: "\"Kind\" IN ('EnableProtection', 'DisableProtection', 'CaptureSnapshot')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Commands_SnapshotMode",
                table: "Commands",
                sql: "\"SnapshotMode\" IS NULL OR \"SnapshotMode\" IN ('Screen', 'Webcam', 'Both')");

            migrationBuilder.CreateTable(
                name: "DeviceSnapshotKeys",
                columns: table => new
                {
                    DeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    FamilyId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PublicKeyBase64 = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceSnapshotKeys", x => x.DeviceId);
                    table.ForeignKey(
                        name: "FK_DeviceSnapshotKeys_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DeviceSnapshotKeys_Families_FamilyId",
                        column: x => x.FamilyId,
                        principalTable: "Families",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeviceSnapshotKeys_FamilyId",
                table: "DeviceSnapshotKeys",
                column: "FamilyId");

            migrationBuilder.CreateTable(
                name: "EncryptedSnapshots",
                columns: table => new
                {
                    CommandId = table.Column<Guid>(type: "TEXT", nullable: false),
                    FamilyId = table.Column<Guid>(type: "TEXT", nullable: false),
                    DesktopDeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RecipientDeviceId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Ciphertext = table.Column<byte[]>(type: "BLOB", nullable: false),
                    ByteLength = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    ExpiresAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EncryptedSnapshots", x => x.CommandId);
                    table.CheckConstraint("CK_EncryptedSnapshots_ByteLength", "\"ByteLength\" >= 62 AND \"ByteLength\" <= 524288");
                    table.ForeignKey(
                        name: "FK_EncryptedSnapshots_Commands_CommandId",
                        column: x => x.CommandId,
                        principalTable: "Commands",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EncryptedSnapshots_Devices_DesktopDeviceId",
                        column: x => x.DesktopDeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EncryptedSnapshots_Devices_RecipientDeviceId",
                        column: x => x.RecipientDeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_EncryptedSnapshots_Families_FamilyId",
                        column: x => x.FamilyId,
                        principalTable: "Families",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EncryptedSnapshots_DesktopDeviceId",
                table: "EncryptedSnapshots",
                column: "DesktopDeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_EncryptedSnapshots_ExpiresAtUtc",
                table: "EncryptedSnapshots",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_EncryptedSnapshots_FamilyId",
                table: "EncryptedSnapshots",
                column: "FamilyId");

            migrationBuilder.CreateIndex(
                name: "IX_EncryptedSnapshots_RecipientDeviceId",
                table: "EncryptedSnapshots",
                column: "RecipientDeviceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EncryptedSnapshots");

            migrationBuilder.DropTable(
                name: "DeviceSnapshotKeys");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Commands_SnapshotMode",
                table: "Commands");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Commands_Kind",
                table: "Commands");

            migrationBuilder.Sql("DELETE FROM \"Commands\" WHERE \"Kind\" = 'CaptureSnapshot';");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Commands_Kind",
                table: "Commands",
                sql: "\"Kind\" IN ('EnableProtection', 'DisableProtection')");

            migrationBuilder.DropColumn(
                name: "SnapshotMode",
                table: "Commands");

            migrationBuilder.DropColumn(
                name: "PayloadReadyAtUtc",
                table: "Commands");
        }
    }
}
