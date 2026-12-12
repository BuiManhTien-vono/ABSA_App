using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HigenAbsa.Modules.Inference.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Wave4HardeningParity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "inference",
                table: "ReviewKeywords",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "inference",
                table: "ReviewAspects",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "inference",
                table: "ReviewAIAnalysis",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                schema: "inference",
                table: "LabelFeedbacks",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_ReviewKeywords_Keyword",
                schema: "inference",
                table: "ReviewKeywords",
                column: "Keyword");

            migrationBuilder.CreateIndex(
                name: "IX_ReviewKeywords_TenantId",
                schema: "inference",
                table: "ReviewKeywords",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ReviewAspects_TenantId",
                schema: "inference",
                table: "ReviewAspects",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_ReviewAIAnalysis_TenantId",
                schema: "inference",
                table: "ReviewAIAnalysis",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_LabelFeedbacks_TenantId",
                schema: "inference",
                table: "LabelFeedbacks",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReviewKeywords_Keyword",
                schema: "inference",
                table: "ReviewKeywords");

            migrationBuilder.DropIndex(
                name: "IX_ReviewKeywords_TenantId",
                schema: "inference",
                table: "ReviewKeywords");

            migrationBuilder.DropIndex(
                name: "IX_ReviewAspects_TenantId",
                schema: "inference",
                table: "ReviewAspects");

            migrationBuilder.DropIndex(
                name: "IX_ReviewAIAnalysis_TenantId",
                schema: "inference",
                table: "ReviewAIAnalysis");

            migrationBuilder.DropIndex(
                name: "IX_LabelFeedbacks_TenantId",
                schema: "inference",
                table: "LabelFeedbacks");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "inference",
                table: "ReviewKeywords");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "inference",
                table: "ReviewAspects");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "inference",
                table: "ReviewAIAnalysis");

            migrationBuilder.DropColumn(
                name: "TenantId",
                schema: "inference",
                table: "LabelFeedbacks");
        }
    }
}
