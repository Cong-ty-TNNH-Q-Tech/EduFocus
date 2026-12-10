using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EduFocus.SqliteDataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddCloudExecutedCommands : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CloudExecutedCommands",
                columns: table => new
                {
                    CommandId = table.Column<Guid>(type: "TEXT(36)", nullable: false),
                    Kind = table.Column<string>(type: "TEXT(32)", maxLength: 32, nullable: false),
                    ResultStatus = table.Column<string>(type: "TEXT(16)", maxLength: 16, nullable: false),
                    ResultCode = table.Column<string>(type: "TEXT(64)", maxLength: 64, nullable: false),
                    AppliedAtUtc = table.Column<string>(type: "TEXT(28)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CloudExecutedCommands", x => x.CommandId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CloudExecutedCommands_AppliedAtUtc",
                table: "CloudExecutedCommands",
                column: "AppliedAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CloudExecutedCommands");
        }
    }
}
