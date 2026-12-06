using System.Net;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed class AnalysesListCommand : AsyncCommand<AnalysesListCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public AnalysesListCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AnalysesListCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AnalysesListCommandSettings settings,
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

        if (settings.Page < 1)
        {
            Console.Error.WriteLine("Номер страницы должен быть больше или равен 1.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.PageSize < 1)
        {
            Console.Error.WriteLine("Размер страницы должен быть больше или равен 1.");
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

            if (settings.CommitId is not null)
            {
                var commitRequestUri = new Uri(
                    scope.BaseUri,
                    $"api/projects/{SelectorPath.Encode(settings.ProjectId)}/commits/{SelectorPath.Encode(settings.CommitId)}/analyses?page={settings.Page}&pageSize={settings.PageSize}").AbsoluteUri;

                var commitResponse = await scope.ApiClient.SendAsync<AnalysisDtoPagedResultDto>(
                    HttpMethod.Get,
                    commitRequestUri,
                    cancellationToken: cancellationToken);

                if (!commitResponse.IsSuccess)
                {
                    Console.Error.WriteLine(commitResponse.Error?.GetMessage() ?? "Не удалось получить анализы коммита.");
                    return commitResponse.Error is not null
                        ? ApiErrorMapper.Map(commitResponse.Error)
                        : ExitCodes.ApiError;
                }

                if (commitResponse.StatusCode != HttpStatusCode.OK || commitResponse.Data is null)
                {
                    Console.Error.WriteLine("Не удалось получить анализы коммита: неожиданный ответ API.");
                    return ExitCodes.ApiError;
                }

                AnalysisOutput.WriteList(scope.Configuration.Output.Format, commitResponse.Data);
                return ExitCodes.Success;
            }

            var requestUri = new Uri(
                scope.BaseUri,
                $"api/projects/{SelectorPath.Encode(settings.ProjectId)}/analyses?page={settings.Page}&pageSize={settings.PageSize}").AbsoluteUri;

            var response = await scope.ApiClient.SendAsync<AnalysisSummaryDtoPagedResultDto>(
                HttpMethod.Get,
                requestUri,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось получить анализы.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Не удалось получить анализы: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            AnalysisOutput.WriteList(scope.Configuration.Output.Format, response.Data);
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
