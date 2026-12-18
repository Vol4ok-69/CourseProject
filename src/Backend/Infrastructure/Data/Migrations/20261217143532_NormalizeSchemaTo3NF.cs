using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace NetScope.Backend.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class NormalizeSchemaTo3NF : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Analyses_AnalysisStatuses_Status",
                table: "Analyses");

            migrationBuilder.DropForeignKey(
                name: "FK_AnalysisResults_Severities_Severity",
                table: "AnalysisResults");

            migrationBuilder.DropForeignKey(
                name: "FK_AnalysisRules_AnalyzerTypes_AnalyzerType",
                table: "AnalysisRules");

            migrationBuilder.DropForeignKey(
                name: "FK_AnalysisRules_Severities_DefaultSeverity",
                table: "AnalysisRules");

            migrationBuilder.DropForeignKey(
                name: "FK_BotNotificationOutbox_BotAccounts_BotAccountId",
                table: "BotNotificationOutbox");

            migrationBuilder.DropForeignKey(
                name: "FK_BotNotificationOutbox_Users_UserId",
                table: "BotNotificationOutbox");

            migrationBuilder.DropForeignKey(
                name: "FK_ProjectRuleSettings_Severities_SeverityOverride",
                table: "ProjectRuleSettings");

            migrationBuilder.DropPrimaryKey(
                name: "PK_BotNotificationOutbox",
                table: "BotNotificationOutbox");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BotNotificationOutbox_Attempts",
                table: "BotNotificationOutbox");

            migrationBuilder.DropColumn(
                name: "Rule",
                table: "AnalysisResults");

            migrationBuilder.RenameTable(
                name: "BotNotificationOutbox",
                newName: "BotNotifications");

            migrationBuilder.RenameColumn(
                name: "SeverityOverride",
                table: "ProjectRuleSettings",
                newName: "SeverityOverrideId");

            migrationBuilder.RenameIndex(
                name: "IX_ProjectRuleSettings_SeverityOverride",
                table: "ProjectRuleSettings",
                newName: "IX_ProjectRuleSettings_SeverityOverrideId");

            migrationBuilder.RenameColumn(
                name: "DefaultSeverity",
                table: "AnalysisRules",
                newName: "DefaultSeverityId");

            migrationBuilder.RenameColumn(
                name: "AnalyzerType",
                table: "AnalysisRules",
                newName: "AnalyzerTypeId");

            migrationBuilder.RenameIndex(
                name: "IX_AnalysisRules_DefaultSeverity",
                table: "AnalysisRules",
                newName: "IX_AnalysisRules_DefaultSeverityId");

            migrationBuilder.RenameIndex(
                name: "IX_AnalysisRules_AnalyzerType",
                table: "AnalysisRules",
                newName: "IX_AnalysisRules_AnalyzerTypeId");

            migrationBuilder.RenameColumn(
                name: "Severity",
                table: "AnalysisResults",
                newName: "SeverityId");

            migrationBuilder.RenameIndex(
                name: "IX_AnalysisResults_Severity",
                table: "AnalysisResults",
                newName: "IX_AnalysisResults_SeverityId");

            migrationBuilder.RenameColumn(
                name: "Status",
                table: "Analyses",
                newName: "AnalysisStatusId");

            migrationBuilder.RenameIndex(
                name: "IX_Analyses_Status_NextAttemptAt_CreatedAt",
                table: "Analyses",
                newName: "IX_Analyses_AnalysisStatusId_NextAttemptAt_CreatedAt");

            migrationBuilder.RenameIndex(
                name: "IX_Analyses_Status_CreatedAt",
                table: "Analyses",
                newName: "IX_Analyses_AnalysisStatusId_CreatedAt");

            migrationBuilder.RenameColumn(
                name: "Status",
                table: "BotNotifications",
                newName: "BotNotificationStatusId");

            migrationBuilder.RenameColumn(
                name: "NotificationType",
                table: "BotNotifications",
                newName: "BotNotificationTypeId");

            migrationBuilder.RenameIndex(
                name: "IX_BotNotificationOutbox_UserId",
                table: "BotNotifications",
                newName: "IX_BotNotifications_UserId");

            migrationBuilder.RenameIndex(
                name: "IX_BotNotificationOutbox_Status_NextAttemptAt",
                table: "BotNotifications",
                newName: "IX_BotNotifications_BotNotificationStatusId_NextAttemptAt");

            migrationBuilder.RenameIndex(
                name: "IX_BotNotificationOutbox_BotAccountId",
                table: "BotNotifications",
                newName: "IX_BotNotifications_BotAccountId");

            migrationBuilder.Sql("""
                ALTER TABLE "BotNotifications"
                ALTER COLUMN "BotNotificationStatusId" TYPE integer
                USING CASE "BotNotificationStatusId"
                    WHEN 'Pending' THEN 0
                    WHEN 'Processing' THEN 1
                    WHEN 'Sent' THEN 2
                    WHEN 'Failed' THEN 3
                    WHEN 'Cancelled' THEN 4
                    ELSE "BotNotificationStatusId"::integer
                END;
                """);

            migrationBuilder.Sql("""
                ALTER TABLE "BotNotifications"
                ALTER COLUMN "BotNotificationTypeId" TYPE integer
                USING CASE "BotNotificationTypeId"
                    WHEN 'AnalysisCompleted' THEN 0
                    WHEN 'AnalysisFailed' THEN 1
                    ELSE "BotNotificationTypeId"::integer
                END;
                """);

            migrationBuilder.AddPrimaryKey(
                name: "PK_BotNotifications",
                table: "BotNotifications",
                column: "Id");

            migrationBuilder.CreateTable(
                name: "BotNotificationStatuses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BotNotificationStatuses", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BotNotificationTypes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BotNotificationTypes", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "BotNotificationStatuses",
                columns: new[] { "Id", "Code", "Name" },
                values: new object[,]
                {
                    { 0, "Pending", "Ожидает отправки" },
                    { 1, "Processing", "В обработке" },
                    { 2, "Sent", "Отправлено" },
                    { 3, "Failed", "Ошибка доставки" },
                    { 4, "Cancelled", "Отменено" }
                });

            migrationBuilder.InsertData(
                table: "BotNotificationTypes",
                columns: new[] { "Id", "Code", "Name" },
                values: new object[,]
                {
                    { 0, "AnalysisCompleted", "Анализ завершён" },
                    { 1, "AnalysisFailed", "Анализ завершился ошибкой" }
                });

            migrationBuilder.CreateIndex(
                name: "IX_BotNotifications_BotNotificationTypeId",
                table: "BotNotifications",
                column: "BotNotificationTypeId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BotNotifications_Attempts",
                table: "BotNotifications",
                sql: "\"Attempts\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_BotNotificationStatuses_Code",
                table: "BotNotificationStatuses",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BotNotificationTypes_Code",
                table: "BotNotificationTypes",
                column: "Code",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Analyses_AnalysisStatuses_AnalysisStatusId",
                table: "Analyses",
                column: "AnalysisStatusId",
                principalTable: "AnalysisStatuses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AnalysisResults_Severities_SeverityId",
                table: "AnalysisResults",
                column: "SeverityId",
                principalTable: "Severities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AnalysisRules_AnalyzerTypes_AnalyzerTypeId",
                table: "AnalysisRules",
                column: "AnalyzerTypeId",
                principalTable: "AnalyzerTypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AnalysisRules_Severities_DefaultSeverityId",
                table: "AnalysisRules",
                column: "DefaultSeverityId",
                principalTable: "Severities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_BotNotifications_BotAccounts_BotAccountId",
                table: "BotNotifications",
                column: "BotAccountId",
                principalTable: "BotAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_BotNotifications_BotNotificationStatuses_BotNotificationSta~",
                table: "BotNotifications",
                column: "BotNotificationStatusId",
                principalTable: "BotNotificationStatuses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_BotNotifications_BotNotificationTypes_BotNotificationTypeId",
                table: "BotNotifications",
                column: "BotNotificationTypeId",
                principalTable: "BotNotificationTypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_BotNotifications_Users_UserId",
                table: "BotNotifications",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ProjectRuleSettings_Severities_SeverityOverrideId",
                table: "ProjectRuleSettings",
                column: "SeverityOverrideId",
                principalTable: "Severities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Analyses_AnalysisStatuses_AnalysisStatusId",
                table: "Analyses");

            migrationBuilder.DropForeignKey(
                name: "FK_AnalysisResults_Severities_SeverityId",
                table: "AnalysisResults");

            migrationBuilder.DropForeignKey(
                name: "FK_AnalysisRules_AnalyzerTypes_AnalyzerTypeId",
                table: "AnalysisRules");

            migrationBuilder.DropForeignKey(
                name: "FK_AnalysisRules_Severities_DefaultSeverityId",
                table: "AnalysisRules");

            migrationBuilder.DropForeignKey(
                name: "FK_BotNotifications_BotAccounts_BotAccountId",
                table: "BotNotifications");

            migrationBuilder.DropForeignKey(
                name: "FK_BotNotifications_BotNotificationStatuses_BotNotificationSta~",
                table: "BotNotifications");

            migrationBuilder.DropForeignKey(
                name: "FK_BotNotifications_BotNotificationTypes_BotNotificationTypeId",
                table: "BotNotifications");

            migrationBuilder.DropForeignKey(
                name: "FK_BotNotifications_Users_UserId",
                table: "BotNotifications");

            migrationBuilder.DropForeignKey(
                name: "FK_ProjectRuleSettings_Severities_SeverityOverrideId",
                table: "ProjectRuleSettings");

            migrationBuilder.DropTable(
                name: "BotNotificationStatuses");

            migrationBuilder.DropTable(
                name: "BotNotificationTypes");

            migrationBuilder.DropPrimaryKey(
                name: "PK_BotNotifications",
                table: "BotNotifications");

            migrationBuilder.DropIndex(
                name: "IX_BotNotifications_BotNotificationTypeId",
                table: "BotNotifications");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BotNotifications_Attempts",
                table: "BotNotifications");

            migrationBuilder.RenameTable(
                name: "BotNotifications",
                newName: "BotNotificationOutbox");

            migrationBuilder.RenameColumn(
                name: "SeverityOverrideId",
                table: "ProjectRuleSettings",
                newName: "SeverityOverride");

            migrationBuilder.RenameIndex(
                name: "IX_ProjectRuleSettings_SeverityOverrideId",
                table: "ProjectRuleSettings",
                newName: "IX_ProjectRuleSettings_SeverityOverride");

            migrationBuilder.RenameColumn(
                name: "DefaultSeverityId",
                table: "AnalysisRules",
                newName: "DefaultSeverity");

            migrationBuilder.RenameColumn(
                name: "AnalyzerTypeId",
                table: "AnalysisRules",
                newName: "AnalyzerType");

            migrationBuilder.RenameIndex(
                name: "IX_AnalysisRules_DefaultSeverityId",
                table: "AnalysisRules",
                newName: "IX_AnalysisRules_DefaultSeverity");

            migrationBuilder.RenameIndex(
                name: "IX_AnalysisRules_AnalyzerTypeId",
                table: "AnalysisRules",
                newName: "IX_AnalysisRules_AnalyzerType");

            migrationBuilder.RenameColumn(
                name: "SeverityId",
                table: "AnalysisResults",
                newName: "Severity");

            migrationBuilder.RenameIndex(
                name: "IX_AnalysisResults_SeverityId",
                table: "AnalysisResults",
                newName: "IX_AnalysisResults_Severity");

            migrationBuilder.RenameColumn(
                name: "AnalysisStatusId",
                table: "Analyses",
                newName: "Status");

            migrationBuilder.RenameIndex(
                name: "IX_Analyses_AnalysisStatusId_NextAttemptAt_CreatedAt",
                table: "Analyses",
                newName: "IX_Analyses_Status_NextAttemptAt_CreatedAt");

            migrationBuilder.RenameIndex(
                name: "IX_Analyses_AnalysisStatusId_CreatedAt",
                table: "Analyses",
                newName: "IX_Analyses_Status_CreatedAt");

            migrationBuilder.RenameColumn(
                name: "BotNotificationTypeId",
                table: "BotNotificationOutbox",
                newName: "NotificationType");

            migrationBuilder.RenameColumn(
                name: "BotNotificationStatusId",
                table: "BotNotificationOutbox",
                newName: "Status");

            migrationBuilder.RenameIndex(
                name: "IX_BotNotifications_UserId",
                table: "BotNotificationOutbox",
                newName: "IX_BotNotificationOutbox_UserId");

            migrationBuilder.RenameIndex(
                name: "IX_BotNotifications_BotNotificationStatusId_NextAttemptAt",
                table: "BotNotificationOutbox",
                newName: "IX_BotNotificationOutbox_Status_NextAttemptAt");

            migrationBuilder.RenameIndex(
                name: "IX_BotNotifications_BotAccountId",
                table: "BotNotificationOutbox",
                newName: "IX_BotNotificationOutbox_BotAccountId");

            migrationBuilder.AddColumn<string>(
                name: "Rule",
                table: "AnalysisResults",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<string>(
                name: "NotificationType",
                table: "BotNotificationOutbox",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "BotNotificationOutbox",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddPrimaryKey(
                name: "PK_BotNotificationOutbox",
                table: "BotNotificationOutbox",
                column: "Id");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BotNotificationOutbox_Attempts",
                table: "BotNotificationOutbox",
                sql: "\"Attempts\" >= 0");

            migrationBuilder.AddForeignKey(
                name: "FK_Analyses_AnalysisStatuses_Status",
                table: "Analyses",
                column: "Status",
                principalTable: "AnalysisStatuses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AnalysisResults_Severities_Severity",
                table: "AnalysisResults",
                column: "Severity",
                principalTable: "Severities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AnalysisRules_AnalyzerTypes_AnalyzerType",
                table: "AnalysisRules",
                column: "AnalyzerType",
                principalTable: "AnalyzerTypes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AnalysisRules_Severities_DefaultSeverity",
                table: "AnalysisRules",
                column: "DefaultSeverity",
                principalTable: "Severities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_BotNotificationOutbox_BotAccounts_BotAccountId",
                table: "BotNotificationOutbox",
                column: "BotAccountId",
                principalTable: "BotAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_BotNotificationOutbox_Users_UserId",
                table: "BotNotificationOutbox",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_ProjectRuleSettings_Severities_SeverityOverride",
                table: "ProjectRuleSettings",
                column: "SeverityOverride",
                principalTable: "Severities",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
