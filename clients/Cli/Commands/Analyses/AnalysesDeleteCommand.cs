using System.Net;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed class AnalysesDeleteCommand : AsyncCommand<AnalysesDeleteCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;
    private readonly IAnsiConsole? _console;

    public AnalysesDeleteCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AnalysesDeleteCommand(CliApiClientFactory clientFactory, IAnsiConsole? console = null)
    {
        _clientFactory = clientFactory;
        _console = console;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AnalysesDeleteCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (!SelectorPath.IsValid(settings.ProjectId))
        {
            Console.Error.WriteLine("Селектор проекта не должен быть пустым; если указано число, оно должно быть положительным.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.AnalysisId <= 0)
        {
            Console.Error.WriteLine("Идентификатор анализа должен быть положительным целым числом.");
            return ExitCodes.InvalidArguments;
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

            if (!settings.Confirm)
            {
                if (_console is null && (Console.IsInputRedirected || Console.IsOutputRedirected || !Environment.UserInteractive))
                {
                    Console.Error.WriteLine("В неинтерактивном режиме требуется подтверждение. Укажите --yes для подтверждения.");
                    return ExitCodes.InvalidArguments;
                }

                var targetConsole = _console ?? AnsiConsole.Console;
                if (!targetConsole.Confirm($"Удалить анализ #{settings.AnalysisId} проекта {settings.ProjectId}?", defaultValue: false))
                {
                    Console.WriteLine("Операция отменена.");
                    return ExitCodes.Success;
                }
            }

            var requestUri = new Uri(
                scope.BaseUri,
                $"api/projects/{SelectorPath.Encode(settings.ProjectId)}/analyses/{settings.AnalysisId}").AbsoluteUri;

            var response = await scope.ApiClient.SendAsync<string>(
                HttpMethod.Delete,
                requestUri,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось удалить анализ.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.NoContent)
            {
                Console.Error.WriteLine("Не удалось удалить анализ: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            if (scope.Configuration.Output.Format == "json")
            {
                Console.WriteLine(CliJson.Serialize(new
                {
                    status = "deleted",
                    projectId = settings.ProjectId,
                    analysisId = settings.AnalysisId
                }));
                return ExitCodes.Success;
            }

            Console.WriteLine($"Анализ #{settings.AnalysisId} удалён.");
            return ExitCodes.Success;
        }
        catch (HttpRequestException)
        {
            Console.Error.WriteLine("Не удалось подключиться к API. Проверьте URL API и сетевое подключение.");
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
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Ошибка: {ex.Message}");
            return ExitCodes.ApiError;
        }
    }
}
