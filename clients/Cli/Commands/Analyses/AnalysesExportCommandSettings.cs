using System.ComponentModel;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed class AnalysesExportCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<ANALYSIS_ID>")]
    [Description("Идентификатор анализа.")]
    public int AnalysisId { get; set; }

    [CommandOption("--group <GROUP>")]
    [Description("Группировка: flat, by-file или by-rule (по умолчанию flat).")]
    public string Group { get; set; } = "flat";

    [CommandOption("--severity <LIST>")]
    [Description("Фильтр по уровням критичности (через запятую или повторно): Critical,Error,Warning,Info.")]
    public string[]? Severity { get; set; }

    [CommandOption("--analyzer <LIST>")]
    [Description("Фильтр по типам анализаторов (через запятую или повторно): CSharp,Security,Sql,Database.")]
    public string[]? Analyzer { get; set; }

    [CommandOption("--rule <LIST>")]
    [Description("Фильтр по кодам правил (через запятую или повторно), например SEC001,CSHARP001.")]
    public string[]? Rule { get; set; }

    [CommandOption("--exclude <PATTERNS>")]
    [Description("Исключить пути, содержащие указанные подстроки (через запятую или повторно).")]
    public string[]? Exclude { get; set; }

    [CommandOption("--no-meta")]
    [Description("Исключить блок метаданных meta из итогового JSON.")]
    public bool NoMeta { get; set; }

    [CommandOption("--compact")]
    [Description("Выводить JSON в одну строку без отступов.")]
    public bool Compact { get; set; }

    [CommandOption("--out <PATH>")]
    [Description("Путь к файлу для сохранения JSON в UTF-8 без BOM (если не указан — вывод в stdout).")]
    public string? OutputPath { get; set; }
}
