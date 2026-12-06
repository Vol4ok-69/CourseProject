using System.ComponentModel;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses.Results;

public sealed class AnalysesResultsGetCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<RESULT_ID>")]
    public int ResultId { get; set; }
}

public sealed class AnalysesResultsQueryCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<ANALYSIS_ID>")]
    public int AnalysisId { get; set; }

    [CommandOption("--severity <SEVERITIES>")]
    [Description("Уровни критичности через запятую: Info, Warning, Error, Critical.")]
    public string? Severities { get; set; }

    [CommandOption("--sort-by <FIELD>")]
    [Description("Поле сортировки: severity, lineNumber, filePath, id.")]
    public string? SortBy { get; set; }

    [CommandOption("--sort-order <ORDER>")]
    [Description("Направление сортировки: asc или desc.")]
    public string? SortOrder { get; set; }

    [CommandOption("--page <NUMBER>")]
    public int? Page { get; set; }

    [CommandOption("--page-size <NUMBER>")]
    public int? PageSize { get; set; }
}