using System.ComponentModel;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed class AnalysesCommitListCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_ID>")]
    [Description("Project ID.")]
    public long ProjectId { get; init; }

    [CommandArgument(1, "<COMMIT_ID>")]
    [Description("Commit ID.")]
    public long CommitId { get; init; }

    [CommandOption("--page <PAGE>")]
    [Description("Page number (starts at 1).")]
    [DefaultValue(1)]
    public int Page { get; init; } = 1;

    [CommandOption("--page-size <PAGE_SIZE>")]
    [Description("Number of items per page.")]
    [DefaultValue(20)]
    public int PageSize { get; init; } = 20;
}
