using System.Globalization;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Common;
using Spectre.Console;

namespace NetScope.Cli.Commands.Analyses;

internal static class AnalysisOutput
{
    public static void Write(string outputFormat, AnalysisDto analysis, bool full = false)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(analysis));
            return;
        }

        var results = analysis.Results?.ToList() ?? [];

        Console.WriteLine($"Id: {analysis.Id?.ToString() ?? string.Empty}");
        Console.WriteLine($"CommitId: {analysis.CommitId?.ToString() ?? string.Empty}");
        Console.WriteLine($"Status: {analysis.Status?.ToString() ?? string.Empty}");
        Console.WriteLine($"CreatedAt: {FormatDate(analysis.CreatedAt)}");
        Console.WriteLine($"StartedAt: {FormatDate(analysis.StartedAt)}");
        Console.WriteLine($"CompletedAt: {FormatDate(analysis.CompletedAt)}");

        if (!string.IsNullOrWhiteSpace(analysis.ErrorMessage))
        {
            Console.WriteLine($"ErrorMessage: {analysis.ErrorMessage}");
        }

        Console.WriteLine($"Results: {results.Count.ToString(CultureInfo.InvariantCulture)}");
        Console.WriteLine($"SeveritySummary: {FormatSeveritySummary(results)}");

        if (results.Count == 0)
        {
            var message = analysis.Status switch
            {
                AnalysisStatus.Completed => "No findings detected.",
                AnalysisStatus.Pending => "Analysis is pending execution.",
                AnalysisStatus.Running => "Analysis is currently running.",
                AnalysisStatus.Failed => "Analysis failed.",
                _ => $"Analysis status: {analysis.Status}."
            };

            Console.WriteLine(message);
            return;
        }

        if (!full)
        {
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title($"Analysis Results ({results.Count})")
            .AddColumn("Id")
            .AddColumn("FilePath")
            .AddColumn("LineNumber")
            .AddColumn("Rule")
            .AddColumn("Message")
            .AddColumn("Severity")
            .AddColumn("Recommendation")
            .AddColumn("AnalyzerType");

        foreach (var result in results)
        {
            table.AddRow(
                Markup.Escape(result.Id?.ToString() ?? string.Empty),
                Markup.Escape(result.FilePath ?? string.Empty),
                Markup.Escape(result.LineNumber?.ToString() ?? string.Empty),
                Markup.Escape(result.Rule ?? string.Empty),
                Markup.Escape(result.Message ?? string.Empty),
                Markup.Escape(result.Severity?.ToString() ?? string.Empty),
                Markup.Escape(result.Recommendation ?? string.Empty),
                Markup.Escape(result.AnalyzerType?.ToString() ?? string.Empty));
        }

        AnsiConsole.Write(table);
    }

    public static void WriteList(string outputFormat, AnalysisSummaryDtoPagedResultDto pageResult)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(pageResult));
            return;
        }

        var items = (pageResult.Items ?? [])
            .Select(item => (item.Id, item.CommitId, item.Status, item.CreatedAt, item.StartedAt, item.CompletedAt))
            .ToList();

        WriteListTable(items, pageResult.Page, pageResult.PageSize, pageResult.TotalCount);
    }

    public static void WriteList(string outputFormat, AnalysisDtoPagedResultDto pageResult)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(pageResult));
            return;
        }

        var items = (pageResult.Items ?? [])
            .Select(item => (item.Id, item.CommitId, item.Status, item.CreatedAt, item.StartedAt, item.CompletedAt))
            .ToList();

        WriteListTable(items, pageResult.Page, pageResult.PageSize, pageResult.TotalCount);
    }

    private static void WriteListTable(
        IReadOnlyList<(int? Id, int? CommitId, AnalysisStatus? Status, DateTimeOffset? CreatedAt, DateTimeOffset? StartedAt, DateTimeOffset? CompletedAt)> items,
        int? page,
        int? pageSize,
        int? totalCount)
    {
        if (items.Count == 0)
        {
            Console.WriteLine("No analyses found.");
        }
        else
        {
            var table = new Table()
                .Border(TableBorder.Rounded)
                .Title("Analyses")
                .AddColumn("Id")
                .AddColumn("CommitId")
                .AddColumn("Status")
                .AddColumn("CreatedAt")
                .AddColumn("StartedAt")
                .AddColumn("CompletedAt");

            foreach (var item in items)
            {
                table.AddRow(
                    item.Id?.ToString() ?? string.Empty,
                    item.CommitId?.ToString() ?? string.Empty,
                    item.Status?.ToString() ?? string.Empty,
                    FormatDate(item.CreatedAt),
                    FormatDate(item.StartedAt),
                    FormatDate(item.CompletedAt));
            }

            AnsiConsole.Write(table);
        }

        Console.WriteLine(
            $"Page: {page ?? 1}, PageSize: {pageSize ?? items.Count}, TotalCount: {totalCount ?? items.Count}");
    }

    public static void WriteGlobalList(string outputFormat, GlobalAnalysisListItemDtoPagedResultDto pageResult)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(pageResult));
            return;
        }

        var items = pageResult.Items?.ToList() ?? [];
        if (items.Count == 0)
        {
            Console.WriteLine("Анализы не найдены.");
        }
        else
        {
            var table = new Table()
                .Border(TableBorder.Rounded)
                .Title("Все анализы")
                .AddColumn("ID")
                .AddColumn("Проект")
                .AddColumn("Коммит")
                .AddColumn("Статус")
                .AddColumn("Замечания (C/E/W/I)")
                .AddColumn("Создан");

            foreach (var item in items)
            {
                var commitShort = string.IsNullOrWhiteSpace(item.CommitHash)
                    ? string.Empty
                    : (item.CommitHash.Length > 7 ? item.CommitHash[..7] : item.CommitHash);

                var counts = $"{item.CriticalCount ?? 0}/{item.ErrorCount ?? 0}/{item.WarningCount ?? 0}/{item.InfoCount ?? 0}";
                var projectLabel = !string.IsNullOrWhiteSpace(item.ProjectName)
                    ? $"{item.ProjectName} (#{item.ProjectId?.ToString(CultureInfo.InvariantCulture) ?? "?"})"
                    : item.ProjectId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

                table.AddRow(
                    Markup.Escape(item.Id?.ToString(CultureInfo.InvariantCulture) ?? string.Empty),
                    Markup.Escape(projectLabel),
                    Markup.Escape(commitShort),
                    Markup.Escape(item.Status?.ToString() ?? string.Empty),
                    Markup.Escape(counts),
                    Markup.Escape(FormatDate(item.CreatedAt)));
            }

            AnsiConsole.Write(table);
        }

        var currentPage = Math.Max(1, pageResult.Page ?? 1);
        var currentPageSize = Math.Max(1, pageResult.PageSize ?? (items.Count > 0 ? items.Count : 20));
        var totalCount = Math.Max(0, pageResult.TotalCount ?? items.Count);
        var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling((double)totalCount / currentPageSize);

        Console.WriteLine($"Страница {currentPage} из {totalPages}, всего {totalCount}");
    }

    private static string FormatSeveritySummary(IReadOnlyList<AnalysisResultDto> results)
    {
        var critical = 0;
        var error = 0;
        var warning = 0;
        var info = 0;
        var unknown = 0;

        foreach (var result in results)
        {
            switch (result.Severity)
            {
                case Severity.Critical:
                    critical++;
                    break;
                case Severity.Error:
                    error++;
                    break;
                case Severity.Warning:
                    warning++;
                    break;
                case Severity.Info:
                    info++;
                    break;
                default:
                    unknown++;
                    break;
            }
        }

        var parts = new List<string>(5)
        {
            $"Critical: {critical}",
            $"Error: {error}",
            $"Warning: {warning}",
            $"Info: {info}"
        };

        if (unknown > 0)
        {
            parts.Add($"Unknown: {unknown}");
        }

        return string.Join(", ", parts);
    }

    private static string FormatDate(DateTimeOffset? date)
    {
        return date?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) ?? string.Empty;
    }

    public static void WriteComparison(string outputFormat, AnalysisComparisonDto comparison, bool showUnchanged = false)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(comparison));
            return;
        }

        var baseEp = comparison.BaseAnalysis;
        var targetEp = comparison.TargetAnalysis;
        var summary = comparison.Summary;
        var delta = summary?.NetDelta ?? 0;
        var deltaText = delta > 0 ? $"+{delta}" : delta.ToString(CultureInfo.InvariantCulture);

        Console.WriteLine($"Базовый анализ: #{baseEp?.Id} (commit {ShortHash(baseEp?.CommitHash)}, {FormatDate(baseEp?.CompletedAt ?? baseEp?.CommitDate)}, замечаний: {baseEp?.FindingsCount ?? 0})");
        Console.WriteLine($"Целевой анализ: #{targetEp?.Id} (commit {ShortHash(targetEp?.CommitHash)}, {FormatDate(targetEp?.CompletedAt ?? targetEp?.CommitDate)}, замечаний: {targetEp?.FindingsCount ?? 0})");
        Console.WriteLine($"Новых: {summary?.AddedCount ?? 0} ({FormatSeverityCounts(summary?.AddedBySeverity)})");
        Console.WriteLine($"Исправленных: {summary?.ResolvedCount ?? 0} ({FormatSeverityCounts(summary?.ResolvedBySeverity)})");
        Console.WriteLine($"Оставшихся: {summary?.UnchangedCount ?? 0} ({FormatSeverityCounts(summary?.UnchangedBySeverity)})");
        Console.WriteLine($"Дельта: {deltaText}");

        WriteFindingsTable($"Новые замечания ({comparison.Added?.Count ?? 0})", comparison.Added);
        WriteFindingsTable($"Исправленные замечания ({comparison.Resolved?.Count ?? 0})", comparison.Resolved);

        if (showUnchanged)
        {
            WriteFindingsTable($"Оставшиеся замечания ({comparison.Unchanged?.Count ?? 0})", comparison.Unchanged);
        }
    }

    private static void WriteFindingsTable(string title, ICollection<AnalysisResultDto>? items)
    {
        if (items is null || items.Count == 0)
        {
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title(Markup.Escape(title))
            .AddColumn("Id")
            .AddColumn("Severity")
            .AddColumn("Rule")
            .AddColumn("FilePath")
            .AddColumn("Line")
            .AddColumn("Message");

        foreach (var item in items)
        {
            table.AddRow(
                Markup.Escape(item.Id?.ToString() ?? string.Empty),
                Markup.Escape(item.Severity?.ToString() ?? string.Empty),
                Markup.Escape(item.Rule ?? string.Empty),
                Markup.Escape(item.FilePath ?? string.Empty),
                Markup.Escape(item.LineNumber?.ToString() ?? string.Empty),
                Markup.Escape(item.Message ?? string.Empty));
        }

        AnsiConsole.Write(table);
    }

    private static string FormatSeverityCounts(SeverityCountsDto? counts)
    {
        return $"Critical: {counts?.Critical ?? 0}, Error: {counts?.Error ?? 0}, Warning: {counts?.Warning ?? 0}, Info: {counts?.Info ?? 0}";
    }

    private static string ShortHash(string? hash)
    {
        if (string.IsNullOrWhiteSpace(hash))
        {
            return string.Empty;
        }

        return hash.Length > 8 ? hash[..8] : hash;
    }
}
