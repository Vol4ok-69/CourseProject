using System.ComponentModel;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed class AnalysesCommitGetCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_ID>")]
    [Description("Project ID.")]
    public long ProjectId { get; init; }

    [CommandArgument(1, "<COMMIT_ID>")]
    [Description("Commit ID.")]
    public long CommitId { get; init; }

    [CommandArgument(2, "<ANALYSIS_ID>")]
    [Description("Analysis ID.")]
    public long AnalysisId { get; init; }

    [CommandOption("--short")]
    [Description("Show only summary table without detailed findings (table output only).")]
    public bool Short { get; init; }

    [CommandOption("--full")]
    [Description("Show full analysis details including all finding fields (table output only).")]
    public bool Full { get; init; }
}
