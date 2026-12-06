using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Common;

namespace NetScope.Cli.Commands.Rules;

internal static class RulesOutput
{
    public static void Write(string outputFormat, AnalysisRuleDto rule)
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
    }

    private static string FormatBool(bool? value) => value switch
    {
        true => "Да",
        false => "Нет",
        null => "Не задано"
    };
}
