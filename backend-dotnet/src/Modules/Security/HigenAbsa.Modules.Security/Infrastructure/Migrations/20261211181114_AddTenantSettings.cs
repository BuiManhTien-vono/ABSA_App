using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HigenAbsa.Modules.Security.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TenantSettings",
                schema: "security",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NegativeSpikeThreshold = table.Column<int>(type: "int", nullable: true),
                    NegativeSpikeWindowMinutes = table.Column<int>(type: "int", nullable: true),
                    TelegramBotTokenEncrypted = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TelegramChatId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    WebhookUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    WeeklyDigestEnabled = table.Column<bool>(type: "bit", nullable: true),
                    WeeklyDigestDayOfWeek = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    WeeklyDigestHour = table.Column<int>(type: "int", nullable: true),
                    WeeklyDigestMinute = table.Column<int>(type: "int", nullable: true),
                    WeeklyDigestRecipientsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantSettings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TenantSettings_TenantId",
                schema: "security",
                table: "TenantSettings",
                column: "TenantId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantSettings",
                schema: "security");
        }
    }
}
