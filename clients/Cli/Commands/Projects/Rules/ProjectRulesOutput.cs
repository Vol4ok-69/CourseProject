using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Common;
using Spectre.Console;

namespace NetScope.Cli.Commands.Projects.Rules;

internal static class ProjectRulesOutput
{
    public static void Write(string outputFormat, ProjectRuleDto rule)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(rule));
            return;
        }

        Console.WriteLine($"ID: {rule.Id?.ToString() ?? string.Empty}");
        Console.WriteLine($"Код: {rule.Code ?? string.Empty}");
        Console.WriteLine($"Название: {rule.Name ?? string.Empty}");
        Console.WriteLine($"Описание: {rule.Description ?? string.Empty}");
        Console.WriteLine($"Анализатор: {rule.AnalyzerType?.ToString() ?? string.Empty}");
        Console.WriteLine($"Критичность по умолчанию: {rule.DefaultSeverity?.ToString() ?? string.Empty}");
        Console.WriteLine($"Активно глобально: {FormatBool(rule.IsActive)}");
        Console.WriteLine($"Включено в проекте: {FormatBool(rule.IsEnabled)}");
    }

    public static void WriteList(string outputFormat, IReadOnlyList<ProjectRuleDto> rules)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(rules));
            return;
        }

        if (rules.Count == 0)
        {
            Console.WriteLine("Правила анализа не найдены.");
            return;
        }

        var table = new Table()
            .Border(TableBorder.Rounded)
            .Title($"Правила анализа ({rules.Count})")
            .AddColumn("ID")
            .AddColumn("Код")
            .AddColumn("Название")
            .AddColumn("Анализатор")
            .AddColumn("Критичность")
            .AddColumn("Активно")
            .AddColumn("Включено");

        foreach (var rule in rules)
        {
            table.AddRow(
                Markup.Escape(rule.Id?.ToString() ?? string.Empty),
                Markup.Escape(rule.Code ?? string.Empty),
                Markup.Escape(rule.Name ?? string.Empty),
                Markup.Escape(rule.AnalyzerType?.ToString() ?? string.Empty),
                Markup.Escape(rule.DefaultSeverity?.ToString() ?? string.Empty),
                Markup.Escape(FormatBool(rule.IsActive)),
                Markup.Escape(FormatBool(rule.IsEnabled)));
        }

        AnsiConsole.Write(table);
    }

    private static string FormatBool(bool? value) => value switch
    {
        true => "Да",
        false => "Нет",
        null => "Не задано"
    };
}