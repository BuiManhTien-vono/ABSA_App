using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HigenAbsa.Modules.Reporting.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Wave4HardeningParity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DailyPlatformSummaries_SummaryDate_PlatformCode",
                schema: "reporting",
                table: "DailyPlatformSummaries");

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "reporting",
                table: "DailyPlatformSummaries",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "reporting",
                table: "AuditLogs",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_DailyPlatformSummaries_TenantId_SummaryDate_PlatformCode",
                schema: "reporting",
                table: "DailyPlatformSummaries",
                columns: new[] { "TenantId", "SummaryDate", "PlatformCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditLogs_TenantId",
                schema: "reporting",
                table: "AuditLogs",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DailyPlatformSummaries_TenantId_SummaryDate_PlatformCode",
                schema: "reporting",
                table: "DailyPlatformSummaries");

            migrationBuilder.DropIndex(
                name: "IX_AuditLogs_TenantId",
                schema: "reporting",
                table: "AuditLogs");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "reporting",
                table: "DailyPlatformSummaries");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "reporting",
                table: "AuditLogs");

            migrationBuilder.CreateIndex(
                name: "IX_DailyPlatformSummaries_SummaryDate_PlatformCode",
                schema: "reporting",
                table: "DailyPlatformSummaries",
                columns: new[] { "SummaryDate", "PlatformCode" },
                unique: true);
        }
    }
}
