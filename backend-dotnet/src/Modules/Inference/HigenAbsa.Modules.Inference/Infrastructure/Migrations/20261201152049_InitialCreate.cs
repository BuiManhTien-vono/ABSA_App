using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HigenAbsa.Modules.Inference.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "inference");

            migrationBuilder.CreateTable(
                name: "ReviewAIAnalysis",
                schema: "inference",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OverallSentiment = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    SentimentScore = table.Column<float>(type: "real", nullable: false),
                    IsSpam = table.Column<bool>(type: "bit", nullable: false),
                    IsIntentQa = table.Column<bool>(type: "bit", nullable: false),
                    CustomerInsight = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    RootCause = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    BusinessRecommendation = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SuggestedSellerResponse = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Language = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    ModelVersion = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReviewAIAnalysis", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReviewAspects",
                schema: "inference",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReviewId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MacroCategory = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    MicroAspect = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Sentiment = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    AspectScore = table.Column<float>(type: "real", nullable: false),
                    AspectThreshold = table.Column<float>(type: "real", nullable: true),
                    SentimentScore = table.Column<float>(type: "real", nullable: false),
                    SentimentThreshold = table.Column<float>(type: "real", nullable: true),
                    EvidenceText = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    EvidenceStart = table.Column<int>(type: "int", nullable: true),
                    EvidenceEnd = table.Column<int>(type: "int", nullable: true),
                    EvidenceSource = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    OverrideReason = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReviewAspects", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ReviewKeywords",
                schema: "inference",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReviewId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Keyword = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Weight = table.Column<float>(type: "real", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReviewKeywords", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReviewAIAnalysis_OverallSentiment",
                schema: "inference",
                table: "ReviewAIAnalysis",
                column: "OverallSentiment");

            migrationBuilder.CreateIndex(
                name: "IX_ReviewAIAnalysis_ReviewId",
                schema: "inference",
                table: "ReviewAIAnalysis",
                column: "ReviewId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReviewAspects_MacroCategory",
                schema: "inference",
                table: "ReviewAspects",
                column: "MacroCategory");

            migrationBuilder.CreateIndex(
                name: "IX_ReviewAspects_ReviewId",
                schema: "inference",
                table: "ReviewAspects",
                column: "ReviewId");

            migrationBuilder.CreateIndex(
                name: "IX_ReviewKeywords_ReviewId",
                schema: "inference",
                table: "ReviewKeywords",
                column: "ReviewId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReviewAIAnalysis",
                schema: "inference");

            migrationBuilder.DropTable(
                name: "ReviewAspects",
                schema: "inference");

            migrationBuilder.DropTable(
                name: "ReviewKeywords",
                schema: "inference");
        }
    }
}
