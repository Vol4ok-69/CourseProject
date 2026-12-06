using System.Net;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed class AnalysesGetCommand : AsyncCommand<AnalysesGetCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public AnalysesGetCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AnalysesGetCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AnalysesGetCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (!SelectorPath.IsValid(settings.ProjectId))
        {
            Console.Error.WriteLine("Селектор проекта не должен быть пустым; если указано число, оно должно быть положительным.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.CommitId is not null && !SelectorPath.IsValid(settings.CommitId))
        {
            Console.Error.WriteLine("Селектор коммита не должен быть пустым; если указано число, оно должно быть положительным.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.AnalysisId <= 0)
        {
            Console.Error.WriteLine("ID анализа должен быть положительным целым числом.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.Short && settings.Full)
        {
            Console.Error.WriteLine("Опции --short и --full нельзя использовать вместе.");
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

            if ((settings.Short || settings.Full) && scope.Configuration.Output.Format == "json")
            {
                Console.Error.WriteLine("Опции --short и --full нельзя использовать с --output json.");
                return ExitCodes.InvalidArguments;
            }

            var relativePath = settings.CommitId is not null
                ? $"api/projects/{SelectorPath.Encode(settings.ProjectId)}/commits/{SelectorPath.Encode(settings.CommitId)}/analyses/{settings.AnalysisId}"
                : $"api/projects/{SelectorPath.Encode(settings.ProjectId)}/analyses/{settings.AnalysisId}";

            var requestUri = new Uri(scope.BaseUri, relativePath).AbsoluteUri;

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

            AnalysisOutput.Write(scope.Configuration.Output.Format, response.Data, settings.Full);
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
