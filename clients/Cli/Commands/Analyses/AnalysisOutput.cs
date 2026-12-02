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

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("Analysis")
            .AddColumn("Field")
            .AddColumn("Value");

        table.AddRow("Id", analysis.Id?.ToString() ?? string.Empty);
        table.AddRow("CommitId", analysis.CommitId?.ToString() ?? string.Empty);
        table.AddRow("Status", analysis.Status?.ToString() ?? string.Empty);
        table.AddRow("CreatedAt", FormatDate(analysis.CreatedAt));
        table.AddRow("StartedAt", FormatDate(analysis.StartedAt));
        table.AddRow("CompletedAt", FormatDate(analysis.CompletedAt));

        if (!string.IsNullOrWhiteSpace(analysis.ErrorMessage))
        {
            table.AddRow("ErrorMessage", analysis.ErrorMessage);
        }

        table.AddRow("Results", results.Count.ToString(CultureInfo.InvariantCulture));
        table.AddRow("SeveritySummary", FormatSeveritySummary(results));

        AnsiConsole.Write(table);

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

        for (var i = 0; i < results.Count; i++)
        {
            var result = results[i];
            var resultTable = new Table()
                .Border(TableBorder.Rounded)
                .Title($"Result {i + 1} of {results.Count}")
                .AddColumn("Field")
                .AddColumn("Value");

            resultTable.AddRow("Id", result.Id?.ToString() ?? string.Empty);
            resultTable.AddRow("FilePath", result.FilePath ?? string.Empty);
            resultTable.AddRow("LineNumber", result.LineNumber?.ToString() ?? string.Empty);
            resultTable.AddRow("Rule", result.Rule ?? string.Empty);
            resultTable.AddRow("Message", result.Message ?? string.Empty);
            resultTable.AddRow("Severity", result.Severity?.ToString() ?? string.Empty);
            resultTable.AddRow("Recommendation", result.Recommendation ?? string.Empty);
            resultTable.AddRow("AnalyzerType", result.AnalyzerType?.ToString() ?? string.Empty);

            AnsiConsole.Write(resultTable);
        }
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

    private static string FormatSeveritySummary(IReadOnlyList<AnalysisResultDto> results)
    {
        if (results.Count == 0)
        {
            return "None";
        }

        var groups = results
            .GroupBy(r => r.Severity?.ToString() ?? "Unknown")
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => $"{g.Key}: {g.Count()}");

        return string.Join(", ", groups);
    }

    private static string FormatDate(DateTimeOffset? date)
    {
        return date?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) ?? string.Empty;
    }
}
