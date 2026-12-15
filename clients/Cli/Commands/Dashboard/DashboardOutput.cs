using System.Globalization;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Common;
using Spectre.Console;

namespace NetScope.Cli.Commands.Dashboard;

internal static class DashboardOutput
{
    public static void Write(string outputFormat, DashboardOverviewDto overview)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(overview));
            return;
        }

        var summary = overview.Summary ?? new DashboardSummaryDto();
        Console.WriteLine($"Проекты: {summary.ProjectsCount ?? 0}");
        Console.WriteLine($"Анализы: {summary.AnalysesCount ?? 0} (активных: {summary.ActiveAnalysesCount ?? 0})");
        Console.WriteLine(
            $"Замечания: {summary.TotalFindingsCount ?? 0} " +
            $"(Critical: {summary.CriticalCount ?? 0}, Error: {summary.ErrorCount ?? 0}, " +
            $"Warning: {summary.WarningCount ?? 0}, Info: {summary.InfoCount ?? 0})");

        var recentProjects = overview.RecentProjects?.ToList() ?? [];
        if (recentProjects.Count > 0)
        {
            var projectsTable = new Table()
                .Border(TableBorder.Rounded)
                .Title($"Недавние проекты ({recentProjects.Count})")
                .AddColumn("ID")
                .AddColumn("Проект")
                .AddColumn("Анализы")
                .AddColumn("Последний статус")
                .AddColumn("Замечания")
                .AddColumn("Critical");

            foreach (var project in recentProjects)
            {
                projectsTable.AddRow(
                    Markup.Escape(project.Id?.ToString(CultureInfo.InvariantCulture) ?? string.Empty),
                    Markup.Escape(project.Name ?? string.Empty),
                    Markup.Escape(project.AnalysesCount?.ToString(CultureInfo.InvariantCulture) ?? "0"),
                    Markup.Escape(project.LatestAnalysisStatus?.ToString() ?? "-"),
                    Markup.Escape(project.LatestFindingsCount?.ToString(CultureInfo.InvariantCulture) ?? "0"),
                    Markup.Escape(project.LatestCriticalCount?.ToString(CultureInfo.InvariantCulture) ?? "0"));
            }

            AnsiConsole.Write(projectsTable);
        }

        var recentAnalyses = overview.RecentAnalyses?.ToList() ?? [];
        if (recentAnalyses.Count > 0)
        {
            var analysesTable = new Table()
                .Border(TableBorder.Rounded)
                .Title($"Последние анализы ({recentAnalyses.Count})")
                .AddColumn("ID")
                .AddColumn("Проект")
                .AddColumn("Коммит")
                .AddColumn("Статус")
                .AddColumn("Замечания (C/E/W/I)")
                .AddColumn("Создан");

            foreach (var analysis in recentAnalyses)
            {
                var commitShort = string.IsNullOrWhiteSpace(analysis.CommitHash)
                    ? string.Empty
                    : (analysis.CommitHash.Length > 7 ? analysis.CommitHash[..7] : analysis.CommitHash);

                var counts = $"{analysis.CriticalCount ?? 0}/{analysis.ErrorCount ?? 0}/{analysis.WarningCount ?? 0}/{analysis.InfoCount ?? 0}";

                analysesTable.AddRow(
                    Markup.Escape(analysis.Id?.ToString(CultureInfo.InvariantCulture) ?? string.Empty),
                    Markup.Escape(analysis.ProjectName ?? string.Empty),
                    Markup.Escape(commitShort),
                    Markup.Escape(analysis.Status?.ToString() ?? string.Empty),
                    Markup.Escape(counts),
                    Markup.Escape(analysis.CreatedAt?.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) ?? string.Empty));
            }

            AnsiConsole.Write(analysesTable);
        }
    }
}
