using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HigenAbsa.Modules.Engagement.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Wave4HardeningParity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DueAt",
                schema: "engagement",
                table: "Tickets",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EscalatedAt",
                schema: "engagement",
                table: "Tickets",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsSlaBreached",
                schema: "engagement",
                table: "Tickets",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "engagement",
                table: "Tickets",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "engagement",
                table: "ReviewResponses",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "engagement",
                table: "ResponseTemplates",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "engagement",
                table: "AutomationRules",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "Notifications",
                schema: "engagement",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Severity = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReferenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReferenceType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    IsRead = table.Column<bool>(type: "bit", nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notifications", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_Status_IsSlaBreached_DueAt",
                schema: "engagement",
                table: "Tickets",
                columns: new[] { "Status", "IsSlaBreached", "DueAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_TenantId",
                schema: "engagement",
                table: "Tickets",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_TenantId_ReviewId",
                schema: "engagement",
                table: "Tickets",
                columns: new[] { "TenantId", "ReviewId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReviewResponses_TenantId",
                schema: "engagement",
                table: "ReviewResponses",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ReviewResponses_TenantId_ReviewId_Auto",
                schema: "engagement",
                table: "ReviewResponses",
                columns: new[] { "TenantId", "ReviewId" },
                unique: true,
                filter: "[ResponseType] = 'AUTOMATIC'");

            migrationBuilder.CreateIndex(
                name: "IX_ResponseTemplates_TenantId",
                schema: "engagement",
                table: "ResponseTemplates",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_AutomationRules_TenantId",
                schema: "engagement",
                table: "AutomationRules",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_StoreId_Type_CreatedAt",
                schema: "engagement",
                table: "Notifications",
                columns: new[] { "StoreId", "Type", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_TenantId",
                schema: "engagement",
                table: "Notifications",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId_IsRead_CreatedAt",
                schema: "engagement",
                table: "Notifications",
                columns: new[] { "UserId", "IsRead", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Notifications",
                schema: "engagement");

            migrationBuilder.DropIndex(
                name: "IX_Tickets_Status_IsSlaBreached_DueAt",
                schema: "engagement",
                table: "Tickets");

            migrationBuilder.DropIndex(
                name: "IX_Tickets_TenantId",
                schema: "engagement",
                table: "Tickets");

            migrationBuilder.DropIndex(
                name: "IX_Tickets_TenantId_ReviewId",
                schema: "engagement",
                table: "Tickets");

            migrationBuilder.DropIndex(
                name: "IX_ReviewResponses_TenantId",
                schema: "engagement",
                table: "ReviewResponses");

            migrationBuilder.DropIndex(
                name: "IX_ReviewResponses_TenantId_ReviewId_Auto",
                schema: "engagement",
                table: "ReviewResponses");

            migrationBuilder.DropIndex(
                name: "IX_ResponseTemplates_TenantId",
                schema: "engagement",
                table: "ResponseTemplates");

            migrationBuilder.DropIndex(
                name: "IX_AutomationRules_TenantId",
                schema: "engagement",
                table: "AutomationRules");

            migrationBuilder.DropColumn(
                name: "DueAt",
                schema: "engagement",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "EscalatedAt",
                schema: "engagement",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "IsSlaBreached",
                schema: "engagement",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "engagement",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "engagement",
                table: "ReviewResponses");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "engagement",
                table: "ResponseTemplates");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "engagement",
                table: "AutomationRules");
        }
    }
}
