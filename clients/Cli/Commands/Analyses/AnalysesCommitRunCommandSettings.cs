using System.ComponentModel;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed class AnalysesCommitRunCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_ID>")]
    [Description("Project ID.")]
    public long ProjectId { get; init; }

    [CommandArgument(1, "<COMMIT_ID>")]
    [Description("Commit ID.")]
    public long CommitId { get; init; }

    [CommandOption("--wait")]
    [Description("Wait for the analysis to complete by polling its status.")]
    public bool Wait { get; init; }

    [CommandOption("--short")]
    [Description("Show only summary table without detailed findings (table output only, requires --wait).")]
    public bool Short { get; init; }

    [CommandOption("--full")]
    [Description("Show full analysis details including all finding fields (table output only, requires --wait).")]
    public bool Full { get; init; }
}
