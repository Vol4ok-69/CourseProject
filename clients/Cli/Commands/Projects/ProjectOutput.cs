using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Common;
using Spectre.Console;

namespace NetScope.Cli.Commands.Projects;

internal static class ProjectOutput
{
    public static void WriteList(string outputFormat, IReadOnlyList<ProjectDto> projects)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(projects));
            return;
        }

        if (projects.Count == 0)
        {
            Console.WriteLine("No projects found.");
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("Projects")
            .AddColumn("Id")
            .AddColumn("Name")
            .AddColumn("RepoUrl");

        foreach (var project in projects)
        {
            table.AddRow(
                project.Id?.ToString() ?? string.Empty,
                project.Name ?? string.Empty,
                project.RepoUrl ?? string.Empty);
        }

        AnsiConsole.Write(table);
    }

    public static void WriteProject(string outputFormat, ProjectDto project)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(project));
            return;
        }

        Console.WriteLine($"Id: {project.Id?.ToString() ?? string.Empty}");
        Console.WriteLine($"Name: {project.Name ?? string.Empty}");
        Console.WriteLine($"RepoUrl: {project.RepoUrl ?? string.Empty}");
        Console.WriteLine($"OwnerId: {project.OwnerId?.ToString() ?? string.Empty}");
    }

    public static void WritePagedList(string outputFormat, ProjectDtoPagedResultDto pageResult)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(pageResult));
            return;
        }

        var items = (pageResult.Items ?? []).ToList();
        WriteList("table", items);
        Console.WriteLine(
            $"Страница: {pageResult.Page ?? 1}, Размер страницы: {pageResult.PageSize ?? items.Count}, Всего: {pageResult.TotalCount ?? items.Count}");
    }

    public static void WriteSyncResult(string outputFormat, GitHubSyncResultDto result)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(result));
            return;
        }

        Console.WriteLine("GitHub sync completed.");
        Console.WriteLine($"Added: {result.Added ?? 0}");
        Console.WriteLine($"Skipped: {result.Skipped ?? 0}");
        Console.WriteLine($"AlreadyCurrent: {result.AlreadyCurrent ?? false}");
        if (result.HistoryClassification is not null)
        {
            Console.WriteLine($"HistoryClassification: {result.HistoryClassification}");
        }
    }
}
