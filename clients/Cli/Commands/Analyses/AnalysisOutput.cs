using System.Globalization;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using Spectre.Console;

namespace NetScope.Cli.Commands.Analyses;

internal static class AnalysisOutput
{
    public static void Write(string outputFormat, AnalysisDto analysis)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(JsonSerializer.Serialize(analysis));
            return;
        }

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

        AnsiConsole.Write(table);
    }

    private static string FormatDate(DateTimeOffset? date)
    {
        return date?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) ?? string.Empty;
    }
}
