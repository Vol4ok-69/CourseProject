using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed class AnalysesExportCommand : AsyncCommand<AnalysesExportCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public AnalysesExportCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AnalysesExportCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AnalysesExportCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (settings.AnalysisId <= 0)
        {
            Console.Error.WriteLine("Идентификатор анализа должен быть положительным целым числом.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.OutputPath is not null && string.IsNullOrWhiteSpace(settings.OutputPath))
        {
            Console.Error.WriteLine("Путь для сохранения файла (--out) не может быть пустым.");
            return ExitCodes.InvalidArguments;
        }

        if (!TryParseGrouping(settings.Group, out var grouping))
        {
            Console.Error.WriteLine("Недопустимое значение --group. Допустимые значения: flat, by-file, by-rule.");
            return ExitCodes.InvalidArguments;
        }

        if (HasEmptyValuesOnly(settings.Severity))
        {
            Console.Error.WriteLine("Опция --severity не может быть пустой.");
            return ExitCodes.InvalidArguments;
        }

        if (!TryParseEnumList<Severity>(settings.Severity, out var severities, out var invalidSeverity))
        {
            Console.Error.WriteLine($"Недопустимое значение --severity '{invalidSeverity}'. Допустимые значения: Critical, Error, Warning, Info.");
            return ExitCodes.InvalidArguments;
        }

        if (HasEmptyValuesOnly(settings.Analyzer))
        {
            Console.Error.WriteLine("Опция --analyzer не может быть пустой.");
            return ExitCodes.InvalidArguments;
        }

        if (!TryParseEnumList<AnalyzerType>(settings.Analyzer, out var analyzers, out var invalidAnalyzer))
        {
            Console.Error.WriteLine($"Недопустимое значение --analyzer '{invalidAnalyzer}'. Допустимые значения: CSharp, Security, Sql, Database.");
            return ExitCodes.InvalidArguments;
        }

        if (HasEmptyValuesOnly(settings.Rule))
        {
            Console.Error.WriteLine("Опция --rule не может быть пустой.");
            return ExitCodes.InvalidArguments;
        }

        if (HasEmptyValuesOnly(settings.Exclude))
        {
            Console.Error.WriteLine("Опция --exclude не может быть пустой.");
            return ExitCodes.InvalidArguments;
        }

        var rules = SplitCommaValues(settings.Rule)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var excludes = SplitCommaValues(settings.Exclude).ToList();

        try
        {
            var clientResult = await _clientFactory.CreateAuthenticatedAsync(settings, cancellationToken: cancellationToken);

            if (!clientResult.IsSuccess)
            {
                if (clientResult.ExitCode == ExitCodes.AuthenticationFailed)
                {
                    Console.Error.WriteLine("Вы не вошли в систему. Сначала выполните 'netscope auth login <USERNAME>'.");
                }
                else
                {
                    Console.Error.WriteLine(clientResult.ErrorMessage);
                }

                return clientResult.ExitCode;
            }

            using var scope = clientResult.Scope!;

            var requestUri = new Uri(scope.BaseUri, $"api/analyses/{settings.AnalysisId}").AbsoluteUri;
            var response = await scope.ApiClient.SendAsync<AnalysisDto>(
                HttpMethod.Get,
                requestUri,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось получить анализ.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Не удалось получить анализ: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            var exportOptions = new FindingsExportOptions
            {
                Grouping = grouping,
                Severities = severities.Count > 0 ? severities : null,
                Analyzers = analyzers.Count > 0 ? analyzers : null,
                Rules = rules.Count > 0 ? rules : null,
                ExcludedPathPatterns = excludes,
                IncludeMetadata = !settings.NoMeta,
                Compact = settings.Compact
            };

            var json = FindingsExportBuilder.BuildJson(response.Data, exportOptions);

            if (settings.OutputPath is not null)
            {
                string fullPath;
                try
                {
                    fullPath = Path.GetFullPath(settings.OutputPath.Trim());
                    var directory = Path.GetDirectoryName(fullPath);
                    if (!string.IsNullOrWhiteSpace(directory))
                    {
                        Directory.CreateDirectory(directory);
                    }

                    var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
                    await File.WriteAllTextAsync(fullPath, json, utf8NoBom, cancellationToken);
                }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
                {
                    Console.Error.WriteLine($"Не удалось сохранить файл экспорта: {ex.Message}");
                    return ExitCodes.InvalidArguments;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine($"Не удалось сохранить файл экспорта: {ex.Message}");
                    return ExitCodes.ApiError;
                }

                if (scope.Configuration.Output.Format == "json")
                {
                    Console.WriteLine(CliJson.Serialize(new
                    {
                        status = "exported",
                        analysisId = settings.AnalysisId,
                        path = fullPath
                    }));
                }
                else
                {
                    Console.WriteLine($"Экспорт сохранён в файл: {fullPath}");
                }

                return ExitCodes.Success;
            }

            Console.WriteLine(json);
            return ExitCodes.Success;
        }
        catch (HttpRequestException)
        {
            Console.Error.WriteLine("Не удалось подключиться к API. Проверьте URL API и сетевое подключение.");
            return ExitCodes.ApiError;
        }
        catch (JsonException)
        {
            Console.Error.WriteLine("API вернул недопустимый формат ответа.");
            return ExitCodes.ApiError;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ExitCodes.Interrupted;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Истекло время ожидания запроса к API.");
            return ExitCodes.ApiError;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("При выполнении команды произошла непредвиденная ошибка.");
            return ExitCodes.UnexpectedError;
        }
    }

    private static bool TryParseGrouping(string? raw, out ExportGroupingMode grouping)
    {
        grouping = ExportGroupingMode.Flat;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return true;
        }

        switch (raw.Trim().ToLowerInvariant())
        {
            case "flat":
                grouping = ExportGroupingMode.Flat;
                return true;
            case "by-file":
                grouping = ExportGroupingMode.ByFile;
                return true;
            case "by-rule":
                grouping = ExportGroupingMode.ByRule;
                return true;
            default:
                return false;
        }
    }

    private static bool HasEmptyValuesOnly(string[]? rawValues) =>
        rawValues is { Length: > 0 } && !SplitCommaValues(rawValues).Any();

    private static IEnumerable<string> SplitCommaValues(string[]? rawValues)
    {
        if (rawValues is null || rawValues.Length == 0)
        {
            yield break;
        }

        foreach (var raw in rawValues)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!string.IsNullOrWhiteSpace(part))
                {
                    yield return part;
                }
            }
        }
    }

    private static bool TryParseEnumList<TEnum>(
        string[]? rawValues,
        out HashSet<TEnum> parsed,
        out string? invalidValue)
        where TEnum : struct, Enum
    {
        parsed = new HashSet<TEnum>();
        invalidValue = null;

        foreach (var item in SplitCommaValues(rawValues))
        {
            if (int.TryParse(item, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ||
                !Enum.TryParse<TEnum>(item, ignoreCase: true, out var enumValue) ||
                !Enum.IsDefined(enumValue))
            {
                invalidValue = item;
                return false;
            }

            parsed.Add(enumValue);
        }

        return true;
    }
}
