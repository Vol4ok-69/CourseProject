using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NetScope.Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAnalysisErrorMessage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ErrorMessage",
                table: "Analyses",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ErrorMessage",
                table: "Analyses");
        }
    }
}
