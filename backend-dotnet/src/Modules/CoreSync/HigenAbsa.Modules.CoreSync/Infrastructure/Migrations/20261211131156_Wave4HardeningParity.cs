using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HigenAbsa.Modules.CoreSync.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Wave4HardeningParity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Reviews_PlatformReviewId",
                schema: "coresync",
                table: "Reviews");

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "coresync",
                table: "StoreConnections",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "coresync",
                table: "Reviews",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "coresync",
                table: "Products",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "coresync",
                table: "Customers",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_StoreConnections_TenantId",
                schema: "coresync",
                table: "StoreConnections",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Reviews_TenantId",
                schema: "coresync",
                table: "Reviews",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Reviews_TenantId_PlatformReviewId",
                schema: "coresync",
                table: "Reviews",
                columns: new[] { "TenantId", "PlatformReviewId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId",
                schema: "coresync",
                table: "Products",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_Customers_TenantId",
                schema: "coresync",
                table: "Customers",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StoreConnections_TenantId",
                schema: "coresync",
                table: "StoreConnections");

            migrationBuilder.DropIndex(
                name: "IX_Reviews_TenantId",
                schema: "coresync",
                table: "Reviews");

            migrationBuilder.DropIndex(
                name: "IX_Reviews_TenantId_PlatformReviewId",
                schema: "coresync",
                table: "Reviews");

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId",
                schema: "coresync",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Customers_TenantId",
                schema: "coresync",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "coresync",
                table: "StoreConnections");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "coresync",
                table: "Reviews");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "coresync",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "coresync",
                table: "Customers");

            migrationBuilder.CreateIndex(
                name: "IX_Reviews_PlatformReviewId",
                schema: "coresync",
                table: "Reviews",
                column: "PlatformReviewId",
                unique: true);
        }
    }
}
