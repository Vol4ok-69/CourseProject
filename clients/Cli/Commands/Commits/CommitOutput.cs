using System.Globalization;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Common;
using Spectre.Console;

namespace NetScope.Cli.Commands.Commits;

internal static class CommitOutput
{
    public static void WriteList(string outputFormat, CommitDtoPagedResultDto pageResult)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(pageResult));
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
                .AddColumn("CommitDate")
                .AddColumn("Message")
                .AddColumn("GitHubUrl");

            foreach (var commit in items)
            {
                table.AddRow(
                    commit.Id?.ToString() ?? string.Empty,
                    commit.ProjectId?.ToString() ?? string.Empty,
                    commit.CommitHash ?? string.Empty,
                    FormatDate(commit.CommitDate),
                    Truncate(commit.Message, 50),
                    commit.GitHubUrl ?? string.Empty);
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
            Console.WriteLine(CliJson.Serialize(commit));
            return;
        }

        Console.WriteLine($"Id: {commit.Id?.ToString() ?? string.Empty}");
        Console.WriteLine($"ProjectId: {commit.ProjectId?.ToString() ?? string.Empty}");
        Console.WriteLine($"CommitHash: {commit.CommitHash ?? string.Empty}");
        Console.WriteLine($"CommitDate: {FormatDate(commit.CommitDate)}");
        if (!string.IsNullOrWhiteSpace(commit.Message))
        {
            Console.WriteLine($"Message: {commit.Message}");
        }
        if (!string.IsNullOrWhiteSpace(commit.GitHubUrl))
        {
            Console.WriteLine($"GitHubUrl: {commit.GitHubUrl}");
        }
    }

    private static string Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var singleLine = value.ReplaceLineEndings(" ").Trim();
        return singleLine.Length <= maxLength
            ? singleLine
            : string.Concat(singleLine.AsSpan(0, maxLength - 3), "...");
    }

    private static string FormatDate(DateTimeOffset? date)
    {
        return date?.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture) ?? string.Empty;
    }
}
