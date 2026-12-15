using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NetScope.Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAnalysisResultDiagnosticFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ColumnNumber",
                table: "AnalysisResults",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DiagnosticCode",
                table: "AnalysisResults",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ColumnNumber",
                table: "AnalysisResults");

            migrationBuilder.DropColumn(
                name: "DiagnosticCode",
                table: "AnalysisResults");
        }
    }
}
