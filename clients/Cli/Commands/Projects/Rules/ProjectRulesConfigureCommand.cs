using System.ComponentModel;
using System.Net;
using System.Text;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Projects.Rules;

public sealed class ProjectRulesConfigureCommandSettings : CliCommandSettings
{
    [CommandArgument(0, "<PROJECT_SELECTOR>")]
    [Description("Селектор проекта (числовой ID, имя или URL репозитория).")]
    public string ProjectId { get; set; } = string.Empty;

    [CommandArgument(1, "<RULE_ID>")]
    [Description("Идентификатор правила анализа.")]
    public int RuleId { get; set; }

    [CommandOption("--severity <LEVEL>")]
    [Description("Переопределение уровня критичности (Info, Warning, Error, Critical).")]
    public string? Severity { get; set; }

    [CommandOption("--reset-severity")]
    [Description("Сбросить проектное переопределение уровня критичности.")]
    public bool ResetSeverity { get; set; }

    [CommandOption("--config <JSON>")]
    [Description("JSON-объект параметров конфигурации правила.")]
    public string? ConfigJson { get; set; }

    [CommandOption("--reset-config")]
    [Description("Сбросить проектную конфигурацию правила к значениям по умолчанию.")]
    public bool ResetConfig { get; set; }

    [CommandOption("--enabled <BOOL>")]
    [Description("Явно включить (true) или отключить (false) правило в проекте.")]
    public bool? Enabled { get; set; }
}

public sealed class ProjectRulesConfigureCommand : AsyncCommand<ProjectRulesConfigureCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public ProjectRulesConfigureCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal ProjectRulesConfigureCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ProjectRulesConfigureCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (!SelectorPath.IsValid(settings.ProjectId))
        {
            Console.Error.WriteLine("Селектор проекта не должен быть пустым; если указано число, оно должно быть положительным.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.RuleId <= 0)
        {
            Console.Error.WriteLine("ID правила должен быть положительным целым числом.");
            return ExitCodes.InvalidArguments;
        }

        var hasSeverity = !string.IsNullOrWhiteSpace(settings.Severity);
        var hasConfig = !string.IsNullOrWhiteSpace(settings.ConfigJson);

        if (hasSeverity && settings.ResetSeverity)
        {
            Console.Error.WriteLine("Нельзя одновременно указать --severity и --reset-severity.");
            return ExitCodes.InvalidArguments;
        }

        if (hasConfig && settings.ResetConfig)
        {
            Console.Error.WriteLine("Нельзя одновременно указать --config и --reset-config.");
            return ExitCodes.InvalidArguments;
        }

        if (!hasSeverity && !settings.ResetSeverity && !hasConfig && !settings.ResetConfig && !settings.Enabled.HasValue)
        {
            Console.Error.WriteLine("Укажите хотя бы один параметр: --severity, --reset-severity, --config, --reset-config или --enabled.");
            return ExitCodes.InvalidArguments;
        }

        Severity? parsedSeverity = null;
        if (hasSeverity)
        {
            if (!Enum.TryParse<Severity>(settings.Severity!.Trim(), ignoreCase: true, out var severityValue) ||
                !Enum.IsDefined(severityValue))
            {
                Console.Error.WriteLine("Некорректный уровень критичности. Допустимые значения: Info, Warning, Error, Critical.");
                return ExitCodes.InvalidArguments;
            }

            parsedSeverity = severityValue;
        }

        JsonElement? parsedConfig = null;
        if (hasConfig)
        {
            try
            {
                using var document = JsonDocument.Parse(settings.ConfigJson!);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    Console.Error.WriteLine("Параметр --config должен быть валидным JSON-объектом.");
                    return ExitCodes.InvalidArguments;
                }

                parsedConfig = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                Console.Error.WriteLine("Параметр --config содержит некорректный JSON.");
                return ExitCodes.InvalidArguments;
            }
        }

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
            var requestUri = new Uri(
                scope.BaseUri,
                $"api/projects/{SelectorPath.Encode(settings.ProjectId)}/rules/{settings.RuleId}").AbsoluteUri;

            bool effectiveIsEnabled;
            if (settings.Enabled.HasValue)
            {
                effectiveIsEnabled = settings.Enabled.Value;
            }
            else
            {
                var currentResponse = await scope.ApiClient.SendAsync<ProjectRuleDto>(
                    HttpMethod.Get,
                    requestUri,
                    content: null,
                    cancellationToken);

                if (!currentResponse.IsSuccess)
                {
                    Console.Error.WriteLine(currentResponse.Error?.GetMessage() ?? "Не удалось получить текущее состояние правила.");
                    return currentResponse.Error is not null
                        ? ApiErrorMapper.Map(currentResponse.Error)
                        : ExitCodes.ApiError;
                }

                if (currentResponse.StatusCode != HttpStatusCode.OK || currentResponse.Data is null)
                {
                    Console.Error.WriteLine("Не удалось получить текущее состояние правила: неожиданный ответ API.");
                    return ExitCodes.ApiError;
                }

                effectiveIsEnabled = currentResponse.Data.IsEnabled ?? true;
            }

            var updateDto = new UpdateProjectRuleDto
            {
                IsEnabled = effectiveIsEnabled,
                SeverityOverride = parsedSeverity.HasValue ? new SeverityOverride2 { Value = parsedSeverity.Value } : null,
                ResetSeverityOverride = settings.ResetSeverity ? true : null,
                Configuration = parsedConfig,
                ResetConfiguration = settings.ResetConfig ? true : null
            };

            var body = new StringContent(
                CliJson.Serialize(updateDto),
                Encoding.UTF8,
                "application/json");

            var response = await scope.ApiClient.SendAsync<ProjectRuleDto>(
                HttpMethod.Put,
                requestUri,
                body,
                cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось обновить конфигурацию правила.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Не удалось обновить конфигурацию правила: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            ProjectRulesOutput.Write(scope.Configuration.Output.Format, response.Data);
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
}
