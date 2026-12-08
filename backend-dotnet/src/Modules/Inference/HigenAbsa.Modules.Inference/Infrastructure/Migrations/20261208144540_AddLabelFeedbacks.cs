using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HigenAbsa.Modules.Inference.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddLabelFeedbacks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LabelFeedbacks",
                schema: "inference",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReviewId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewText = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PredictedOverall = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    CorrectedOverall = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    CorrectedAspectsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SubmittedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ExportedForTraining = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LabelFeedbacks", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LabelFeedbacks_CorrectedOverall",
                schema: "inference",
                table: "LabelFeedbacks",
                column: "CorrectedOverall");

            migrationBuilder.CreateIndex(
                name: "IX_LabelFeedbacks_ExportedForTraining",
                schema: "inference",
                table: "LabelFeedbacks",
                column: "ExportedForTraining");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LabelFeedbacks",
                schema: "inference");
        }
    }
}
