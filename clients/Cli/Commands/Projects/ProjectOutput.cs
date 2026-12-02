using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using Spectre.Console;

namespace NetScope.Cli.Commands.Projects;

internal static class ProjectOutput
{
    public static void WriteList(string outputFormat, IReadOnlyList<ProjectDto> projects)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(JsonSerializer.Serialize(projects));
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
            .AddColumn("RepoUrl")
            .AddColumn("OwnerId");

        foreach (var project in projects)
        {
            table.AddRow(
                project.Id?.ToString() ?? string.Empty,
                project.Name ?? string.Empty,
                project.RepoUrl ?? string.Empty,
                project.OwnerId?.ToString() ?? string.Empty);
        }

        AnsiConsole.Write(table);
    }

    public static void WriteProject(string outputFormat, ProjectDto project)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(JsonSerializer.Serialize(project));
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("Project")
            .AddColumn("Field")
            .AddColumn("Value");

        table.AddRow("Id", project.Id?.ToString() ?? string.Empty);
        table.AddRow("Name", project.Name ?? string.Empty);
        table.AddRow("RepoUrl", project.RepoUrl ?? string.Empty);
        table.AddRow("OwnerId", project.OwnerId?.ToString() ?? string.Empty);

        AnsiConsole.Write(table);
    }

    public static void WriteSyncResult(string outputFormat, GitHubSyncResultDto result)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(JsonSerializer.Serialize(result));
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title("GitHub Sync Result")
            .AddColumn("Field")
            .AddColumn("Value");

        table.AddRow("Added", result.Added?.ToString() ?? "0");
        table.AddRow("Skipped", result.Skipped?.ToString() ?? "0");
        table.AddRow("AlreadyCurrent", result.AlreadyCurrent?.ToString() ?? "false");
        table.AddRow("HistoryClassification", result.HistoryClassification?.ToString() ?? string.Empty);

        AnsiConsole.Write(table);
    }
}
