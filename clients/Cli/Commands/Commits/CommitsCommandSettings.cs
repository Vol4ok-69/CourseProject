using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Commits;

public sealed class CommitsListCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_SELECTOR>")]
    public string ProjectId { get; set; } = string.Empty;

    [CommandOption("--page <NUMBER>")]
    public int Page { get; set; } = 1;

    [CommandOption("--page-size <NUMBER>")]
    public int PageSize { get; set; } = 20;
}

public sealed class CommitsGetCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_SELECTOR>")]
    public string ProjectId { get; set; } = string.Empty;

    [CommandArgument(1, "<COMMIT_SELECTOR>")]
    public string CommitId { get; set; } = string.Empty;
}

public sealed class CommitsCreateCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_SELECTOR>")]
    public string ProjectId { get; set; } = string.Empty;

    [CommandOption("--url <COMMIT_URL>")]
    public string CommitUrl { get; set; } = string.Empty;
}
