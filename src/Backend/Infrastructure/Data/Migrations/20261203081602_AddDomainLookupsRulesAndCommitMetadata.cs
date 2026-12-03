using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDomainLookupsRulesAndCommitMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "AnalyzerType", table: "AnalysisResults");
            migrationBuilder.AddColumn<int>(name: "RuleId", table: "AnalysisResults", type: "integer", nullable: false);

            migrationBuilder.AddColumn<string>(
                name: "GitHubUrl",
                table: "Commits",
                type: "text",
                nullable: false);

            migrationBuilder.AddColumn<string>(
                name: "Message",
                table: "Commits",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AnalysisStatuses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnalysisStatuses", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AnalyzerTypes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnalyzerTypes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Severities",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Severities", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AnalysisRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Code = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    AnalyzerType = table.Column<int>(type: "integer", nullable: false),
                    DefaultSeverity = table.Column<int>(type: "integer", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnalysisRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AnalysisRules_AnalyzerTypes_AnalyzerType",
                        column: x => x.AnalyzerType,
                        principalTable: "AnalyzerTypes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AnalysisRules_Severities_DefaultSeverity",
                        column: x => x.DefaultSeverity,
                        principalTable: "Severities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProjectRuleSettings",
                columns: table => new
                {
                    ProjectId = table.Column<int>(type: "integer", nullable: false),
                    RuleId = table.Column<int>(type: "integer", nullable: false),
                    IsEnabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    SeverityOverride = table.Column<int>(type: "integer", nullable: true),
                    Configuration = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectRuleSettings", x => new { x.ProjectId, x.RuleId });
                    table.ForeignKey(
                        name: "FK_ProjectRuleSettings_AnalysisRules_RuleId",
                        column: x => x.RuleId,
                        principalTable: "AnalysisRules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProjectRuleSettings_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProjectRuleSettings_Severities_SeverityOverride",
                        column: x => x.SeverityOverride,
                        principalTable: "Severities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "AnalysisStatuses",
                columns: new[] { "Id", "Code", "Name" },
                values: new object[,]
                {
                    { 0, "Pending", "Ожидает выполнения" },
                    { 1, "Running", "Выполняется" },
                    { 2, "Completed", "Завершён" },
                    { 3, "Failed", "Ошибка" }
                });

            migrationBuilder.InsertData(
                table: "AnalyzerTypes",
                columns: new[] { "Id", "Code", "Name" },
                values: new object[,]
                {
                    { 0, "CSharp", "C# Анализатор" },
                    { 1, "Database", "Анализатор БД" },
                    { 2, "Sql", "SQL Анализатор" },
                    { 3, "Security", "Анализатор безопасности" }
                });

            migrationBuilder.InsertData(
                table: "Severities",
                columns: new[] { "Id", "Code", "Name" },
                values: new object[,]
                {
                    { 0, "Info", "Информация" },
                    { 1, "Warning", "Предупреждение" },
                    { 2, "Error", "Ошибка" },
                    { 3, "Critical", "Критическая" }
                });

            migrationBuilder.InsertData(
                table: "AnalysisRules",
                columns: new[] { "Id", "AnalyzerType", "Code", "DefaultSeverity", "Description", "IsActive", "Name" },
                values: new object[,]
                {
                    { 1, 0, "CSHARP001", 1, null, true, "Large Class" },
                    { 2, 0, "CSHARP002", 1, null, true, "Long Method" },
                    { 3, 2, "SQL001", 3, null, true, "Unsafe SQL Query" },
                    { 4, 2, "SQL002", 1, null, true, "SELECT * Usage" },
                    { 5, 3, "SEC001", 3, null, true, "Hardcoded Secrets" },
                    { 6, 3, "SEC002", 3, null, true, "Plaintext Config Secrets" },
                    { 7, 3, "SEC003", 2, null, true, "Insecure CORS" },
                    { 8, 3, "SEC004", 2, null, true, "Weak Cryptography" },
                    { 9, 3, "SEC005", 3, null, true, "Disabled Certificate Validation" },
                    { 10, 1, "DB01", 1, null, true, "Database Rule 01" },
                    { 11, 1, "DB02", 1, null, true, "Database Rule 02" },
                    { 12, 1, "DB03", 1, null, true, "Database Rule 03" },
                    { 13, 1, "DB04", 1, null, true, "Database Rule 04" },
                    { 14, 1, "DB05", 1, null, true, "Database Rule 05" },
                    { 15, 1, "DB_CONTAINER_UNAVAILABLE", 1, null, true, "Database Container Unavailable" },
                    { 16, 1, "MISSING_DBCONTEXT", 0, null, true, "Missing DbContext" },
                    { 17, 1, "DB_ROSLYN_WARNING", 1, null, true, "Roslyn Warning" },
                    { 18, 1, "DB_EXTRACTION_ERROR", 2, null, true, "Model Extraction Error" },
                    { 19, 1, "CONTAINER_ERROR", 2, null, true, "Database Container Error" },
                    { 20, 1, "CONTAINER_TIMEOUT", 2, null, true, "Database Container Timeout" },
                    { 21, 1, "INTERNAL_ANALYZER_ERROR", 2, null, true, "Internal Database Analyzer Error" },
                    { 22, 1, "UNSUPPORTED_FLUENT_API", 1, null, true, "Unsupported Fluent API" },
                    { 23, 1, "SYNTAX_ERROR", 2, null, true, "Database Model Syntax Error" },
                    { 24, 1, "AMBIGUOUS_MODEL", 1, null, true, "Ambiguous Database Model" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_AnalysisResults_RuleId",
                table: "AnalysisResults",
                column: "RuleId");

            migrationBuilder.CreateIndex(
                name: "IX_AnalysisResults_Severity",
                table: "AnalysisResults",
                column: "Severity");

            migrationBuilder.CreateIndex(
                name: "IX_AnalysisRules_AnalyzerType",
                table: "AnalysisRules",
                column: "AnalyzerType");

            migrationBuilder.CreateIndex(
                name: "IX_AnalysisRules_Code",
                table: "AnalysisRules",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AnalysisRules_DefaultSeverity",
                table: "AnalysisRules",
                column: "DefaultSeverity");

            migrationBuilder.CreateIndex(
                name: "IX_AnalysisStatuses_Code",
                table: "AnalysisStatuses",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AnalyzerTypes_Code",
                table: "AnalyzerTypes",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectRuleSettings_RuleId",
                table: "ProjectRuleSettings",
                column: "RuleId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectRuleSettings_SeverityOverride",
                table: "ProjectRuleSettings",
                column: "SeverityOverride");

            migrationBuilder.CreateIndex(
                name: "IX_Severities_Code",
                table: "Severities",
                column: "Code",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Analyses_AnalysisStatuses_Status",
                table: "Analyses",
                column: "Status",
                principalTable: "AnalysisStatuses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AnalysisResults_AnalysisRules_RuleId",
                table: "AnalysisResults",
                column: "RuleId",
                principalTable: "AnalysisRules",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AnalysisResults_Severities_Severity",
                table: "AnalysisResults",
                column: "Severity",
                principalTable: "Severities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Analyses_AnalysisStatuses_Status",
                table: "Analyses");

            migrationBuilder.DropForeignKey(
                name: "FK_AnalysisResults_AnalysisRules_RuleId",
                table: "AnalysisResults");

            migrationBuilder.DropForeignKey(
                name: "FK_AnalysisResults_Severities_Severity",
                table: "AnalysisResults");

            migrationBuilder.DropTable(
                name: "AnalysisStatuses");

            migrationBuilder.DropTable(
                name: "ProjectRuleSettings");

            migrationBuilder.DropTable(
                name: "AnalysisRules");

            migrationBuilder.DropTable(
                name: "AnalyzerTypes");

            migrationBuilder.DropTable(
                name: "Severities");

            migrationBuilder.DropIndex(
                name: "IX_AnalysisResults_RuleId",
                table: "AnalysisResults");

            migrationBuilder.DropIndex(
                name: "IX_AnalysisResults_Severity",
                table: "AnalysisResults");

            migrationBuilder.DropColumn(
                name: "GitHubUrl",
                table: "Commits");

            migrationBuilder.DropColumn(
                name: "Message",
                table: "Commits");

            migrationBuilder.RenameColumn(
                name: "RuleId",
                table: "AnalysisResults",
                newName: "AnalyzerType");
        }
    }
}
