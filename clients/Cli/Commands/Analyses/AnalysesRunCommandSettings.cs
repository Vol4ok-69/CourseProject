using System.ComponentModel;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public class AnalysesDetailCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_SELECTOR>")]
    public string ProjectId { get; set; } = string.Empty;

    [CommandOption("--short")]
    public bool Short { get; set; }

    [CommandOption("--full")]
    public bool Full { get; set; }
}

public sealed class AnalysesRunCommandSettings : AnalysesDetailCommandSettings
{
    [CommandOption("--commit <COMMIT_SELECTOR>")]
    [Description("Селектор коммита.")]
    public string? CommitId { get; set; }

    [CommandOption("--wait")]
    public bool Wait { get; set; }
}

public sealed class AnalysesListCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_SELECTOR>")]
    public string ProjectId { get; set; } = string.Empty;

    [CommandOption("--commit <COMMIT_SELECTOR>")]
    [Description("Селектор коммита.")]
    public string? CommitId { get; set; }

    [CommandOption("--page <NUMBER>")]
    public int Page { get; set; } = 1;

    [CommandOption("--page-size <NUMBER>")]
    public int PageSize { get; set; } = 20;
}

public sealed class AnalysesGetCommandSettings : AnalysesDetailCommandSettings
{
    [CommandArgument(1, "<ANALYSIS_ID>")]
    public int AnalysisId { get; set; }

    [CommandOption("--commit <COMMIT_SELECTOR>")]
    [Description("Селектор коммита.")]
    public string? CommitId { get; set; }
}

public sealed class AnalysesGetByIdCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<ANALYSIS_ID>")]
    public int AnalysisId { get; set; }

    [CommandOption("--short")]
    public bool Short { get; set; }

    [CommandOption("--full")]
    public bool Full { get; set; }
}

public sealed class AnalysesDeleteCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_SELECTOR>")]
    [Description("Селектор проекта (ID или имя).")]
    public string ProjectId { get; set; } = string.Empty;

    [CommandArgument(1, "<ANALYSIS_ID>")]
    [Description("Идентификатор анализа.")]
    public int AnalysisId { get; set; }

    [CommandOption("-y|--yes")]
    [Description("Подтвердить удаление анализа без интерактивного запроса.")]
    public bool Confirm { get; set; }
}

public sealed class AnalysesClearFailedCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_SELECTOR>")]
    [Description("Селектор проекта (ID или имя).")]
    public string ProjectId { get; set; } = string.Empty;

    [CommandOption("-y|--yes")]
    [Description("Подтвердить удаление всех ошибочных анализов без интерактивного запроса.")]
    public bool Confirm { get; set; }
}

public sealed class AnalysesListAllCommandSettings : CliCommandSettings
{
    [CommandOption("--project <PROJECT_ID>")]
    [Description("Фильтр по числовому идентификатору проекта.")]
    public int? ProjectId { get; set; }

    [CommandOption("--status <STATUS>")]
    [Description("Фильтр по статусу анализа: Pending, Running, Completed или Failed.")]
    public string? Status { get; set; }

    [CommandOption("--all")]
    [Description("Показать анализы всех пользователей (только для администратора).")]
    public bool All { get; set; }

    [CommandOption("--page <NUMBER>")]
    [Description("Номер страницы (по умолчанию 1).")]
    public int Page { get; set; } = 1;

    [CommandOption("--page-size <NUMBER>")]
    [Description("Размер страницы (от 1 до 100, по умолчанию 20).")]
    public int PageSize { get; set; } = 20;
}

public sealed class AnalysesDeleteByIdCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<ANALYSIS_ID>")]
    [Description("Идентификатор анализа.")]
    public int AnalysisId { get; set; }

    [CommandOption("-y|--yes")]
    [Description("Подтвердить удаление анализа без интерактивного запроса.")]
    public bool Confirm { get; set; }
}
