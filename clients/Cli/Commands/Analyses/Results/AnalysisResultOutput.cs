using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Common;
using Spectre.Console;

namespace NetScope.Cli.Commands.Analyses.Results;

internal static class AnalysisResultOutput
{
    public static void Write(string outputFormat, AnalysisResultDto result)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(result));
            return;
        }

        Console.WriteLine($"ID: {result.Id?.ToString() ?? string.Empty}");
        Console.WriteLine($"Файл: {FormatLocation(result)}");
        Console.WriteLine($"Строка: {result.LineNumber?.ToString() ?? string.Empty}");
        if (result.ColumnNumber is > 0)
        {
            Console.WriteLine($"Столбец: {result.ColumnNumber.Value}");
        }
        Console.WriteLine($"Правило: {FormatRule(result)}");
        Console.WriteLine($"Сообщение: {result.Message ?? string.Empty}");
        Console.WriteLine($"Критичность: {result.Severity?.ToString() ?? string.Empty}");
        Console.WriteLine($"Рекомендация: {result.Recommendation ?? string.Empty}");
        Console.WriteLine($"Анализатор: {result.AnalyzerType?.ToString() ?? string.Empty}");
    }

    public static void WriteList(string outputFormat, AnalysisResultDtoPagedResultDto pageResult)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(pageResult));
            return;
        }

        var items = (pageResult.Items ?? []).ToList();

        if (items.Count == 0)
        {
            Console.WriteLine("Результаты анализа не найдены.");
        }
        else
        {
            var table = new Table()
                .Border(TableBorder.Rounded)
                .Title($"Результаты анализа ({items.Count})")
                .AddColumn("ID")
                .AddColumn("Файл")
                .AddColumn("Строка")
                .AddColumn("Правило")
                .AddColumn("Сообщение")
                .AddColumn("Критичность")
                .AddColumn("Рекомендация")
                .AddColumn("Анализатор");

            foreach (var item in items)
            {
                var lineText = item.ColumnNumber is > 0
                    ? $"{item.LineNumber}:{item.ColumnNumber}"
                    : item.LineNumber?.ToString() ?? string.Empty;

                table.AddRow(
                    Markup.Escape(item.Id?.ToString() ?? string.Empty),
                    Markup.Escape(FormatLocation(item)),
                    Markup.Escape(lineText),
                    Markup.Escape(FormatRule(item)),
                    Markup.Escape(item.Message ?? string.Empty),
                    Markup.Escape(item.Severity?.ToString() ?? string.Empty),
                    Markup.Escape(item.Recommendation ?? string.Empty),
                    Markup.Escape(item.AnalyzerType?.ToString() ?? string.Empty));
            }

            AnsiConsole.Write(table);
        }

        Console.WriteLine(
            $"Страница: {pageResult.Page ?? 1}, Размер страницы: {pageResult.PageSize ?? items.Count}, Всего: {pageResult.TotalCount ?? items.Count}");
    }

    private static string FormatLocation(AnalysisResultDto result)
    {
        var file = result.FilePath ?? string.Empty;
        if (result.LineNumber is > 0)
        {
            return result.ColumnNumber is > 0
                ? $"{file}:{result.LineNumber}:{result.ColumnNumber}"
                : $"{file}:{result.LineNumber}";
        }

        return file;
    }

    private static string FormatRule(AnalysisResultDto result)
    {
        var code = result.Rule ?? string.Empty;
        return !string.IsNullOrWhiteSpace(result.DiagnosticCode)
            ? $"{code} ({result.DiagnosticCode})"
            : code;
    }
}
