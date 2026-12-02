using System.Globalization;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using Spectre.Console;

namespace NetScope.Cli.Commands.Commits;

internal static class CommitOutput
{
    public static void WriteList(string outputFormat, CommitDtoPagedResultDto pageResult)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(JsonSerializer.Serialize(pageResult));
            return;
        }

        var items = pageResult.Items?.ToList() ?? [];

        if (items.Count == 0)
        {
            Console.WriteLine("No commits found.");
        }
        else
        {
            var table = new Table()
                .Border(TableBorder.Rounded)
                .Title("Commits")
                .AddColumn("Id")
                .AddColumn("ProjectId")
                .AddColumn("CommitHash")
                .AddColumn("CommitDate");

            foreach (var commit in items)
            {
                table.AddRow(
                    commit.Id?.ToString() ?? string.Empty,
                    commit.ProjectId?.ToString() ?? string.Empty,
                    commit.CommitHash ?? string.Empty,
                    FormatDate(commit.CommitDate));
            }

            AnsiConsole.Write(table);
        }

        Console.WriteLine(
            $"Page: {pageResult.Page ?? 1}, PageSize: {pageResult.PageSize ?? items.Count}, TotalCount: {pageResult.TotalCount ?? items.Count}");
    }

    public static void WriteCommit(string outputFormat, CommitDto commit)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(JsonSerializer.Serialize(commit));
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("Commit")
            .AddColumn("Field")
            .AddColumn("Value");

        table.AddRow("Id", commit.Id?.ToString() ?? string.Empty);
        table.AddRow("ProjectId", commit.ProjectId?.ToString() ?? string.Empty);
        table.AddRow("CommitHash", commit.CommitHash ?? string.Empty);
        table.AddRow("CommitDate", FormatDate(commit.CommitDate));

        AnsiConsole.Write(table);
    }

    private static string FormatDate(DateTimeOffset? date)
    {
        return date?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) ?? string.Empty;
    }
}
