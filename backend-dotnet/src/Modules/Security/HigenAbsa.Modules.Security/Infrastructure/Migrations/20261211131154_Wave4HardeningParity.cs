using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HigenAbsa.Modules.Security.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Wave4HardeningParity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "security",
                table: "SystemUsers",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "security",
                table: "RefreshTokens",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "Tenants",
                schema: "security",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    PlanTier = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    QuotaPerMonth = table.Column<int>(type: "int", nullable: false),
                    UsedQuotaThisMonth = table.Column<int>(type: "int", nullable: false),
                    QuotaPeriodStart = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tenants", x => x.Id);
                });

            migrationBuilder.InsertData(
                schema: "security",
                table: "Tenants",
                columns: new[] { "Id", "CreatedAt", "IsActive", "Name", "PlanTier", "QuotaPerMonth", "QuotaPeriodStart", "UpdatedAt", "UsedQuotaThisMonth" },
                values: new object[] { new Guid("00000000-0000-0000-0000-000000000001"), new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), true, "HIGEN Default Tenant", "ENTERPRISE", 100000, new DateTimeOffset(new DateTime(2026, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), null, 0 });

            migrationBuilder.CreateIndex(
                name: "IX_SystemUsers_TenantId",
                schema: "security",
                table: "SystemUsers",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_TenantId",
                schema: "security",
                table: "RefreshTokens",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Tenants",
                schema: "security");

            migrationBuilder.DropIndex(
                name: "IX_SystemUsers_TenantId",
                schema: "security",
                table: "SystemUsers");

            migrationBuilder.DropIndex(
                name: "IX_RefreshTokens_TenantId",
                schema: "security",
                table: "RefreshTokens");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "security",
                table: "SystemUsers");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "security",
                table: "RefreshTokens");
        }
    }
}
