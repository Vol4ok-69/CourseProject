using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Commits;

public sealed class CommitsListCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_ID>")]
    public int ProjectId { get; set; }

    [CommandOption("--page <NUMBER>")]
    public int Page { get; set; } = 1;

    [CommandOption("--page-size <NUMBER>")]
    public int PageSize { get; set; } = 20;
}

public sealed class CommitsGetCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_ID>")]
    public int ProjectId { get; set; }

    [CommandArgument(1, "<COMMIT_ID>")]
    public int CommitId { get; set; }
}

public sealed class CommitsCreateCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_ID>")]
    public int ProjectId { get; set; }

    [CommandOption("--hash <HASH>")]
    public string Hash { get; set; } = string.Empty;

    [CommandOption("--date <ISO_DATE>")]
    public string Date { get; set; } = string.Empty;
}
