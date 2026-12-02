using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed class AnalysesRunCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_ID>")]
    public int ProjectId { get; set; }

    [CommandOption("--commit <COMMIT>")]
    public string? Commit { get; set; }

    [CommandOption("--wait")]
    public bool Wait { get; set; }
}
