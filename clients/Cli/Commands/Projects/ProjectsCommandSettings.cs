using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Projects;

public class ProjectsCommandSettings : CliCommandSettings
{
}

public class ProjectIdCommandSettings : ProjectsCommandSettings
{
    [CommandArgument(0, "<ID>")]
    public int Id { get; set; }
}

public sealed class ProjectsCreateCommandSettings : ProjectsCommandSettings
{
    [CommandOption("--name <NAME>")]
    public string Name { get; set; } = string.Empty;

    [CommandOption("--repo-url <URL>")]
    public string RepoUrl { get; set; } = string.Empty;
}

public sealed class ProjectsUpdateCommandSettings : ProjectIdCommandSettings
{
    [CommandOption("--name <NAME>")]
    public string Name { get; set; } = string.Empty;

    [CommandOption("--repo-url <URL>")]
    public string RepoUrl { get; set; } = string.Empty;
}

public sealed class ProjectsDeleteCommandSettings : ProjectIdCommandSettings
{
    [CommandOption("-y|--yes")]
    public bool Confirm { get; set; }
}
