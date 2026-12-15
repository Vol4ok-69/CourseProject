using System.Globalization;
using System.Net;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed class AnalysesListAllCommand : AsyncCommand<AnalysesListAllCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public AnalysesListAllCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AnalysesListAllCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AnalysesListAllCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (settings.ProjectId is <= 0)
        {
            Console.Error.WriteLine("Идентификатор проекта (--project) должен быть положительным целым числом.");
            return ExitCodes.InvalidArguments;
        }

        AnalysisStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(settings.Status))
        {
            var trimmedStatus = settings.Status.Trim();
            if (int.TryParse(trimmedStatus, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) ||
                !Enum.TryParse<AnalysisStatus>(trimmedStatus, ignoreCase: true, out var statusValue) ||
                !Enum.IsDefined(statusValue))
            {
                Console.Error.WriteLine("Недопустимый статус (--status). Допустимые значения: Pending, Running, Completed, Failed.");
                return ExitCodes.InvalidArguments;
            }

            parsedStatus = statusValue;
        }

        if (settings.Page < 1)
        {
            Console.Error.WriteLine("Номер страницы (--page) должен быть больше или равен 1.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.PageSize is < 1 or > 100)
        {
            Console.Error.WriteLine("Размер страницы (--page-size) должен находиться в диапазоне от 1 до 100.");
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

            var queryParts = new List<string>
            {
                $"page={settings.Page}",
                $"pageSize={settings.PageSize}"
            };

            if (settings.ProjectId.HasValue)
            {
                queryParts.Add($"projectId={settings.ProjectId.Value}");
            }

            if (parsedStatus.HasValue)
            {
                queryParts.Add($"status={parsedStatus.Value}");
            }

            if (settings.All)
            {
                queryParts.Add("all=true");
            }

            var requestUri = new Uri(scope.BaseUri, $"api/analyses?{string.Join("&", queryParts)}").AbsoluteUri;

            var response = await scope.ApiClient.SendAsync<GlobalAnalysisListItemDtoPagedResultDto>(
                HttpMethod.Get,
                requestUri,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось получить глобальный список анализов.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Не удалось получить глобальный список анализов: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            AnalysisOutput.WriteGlobalList(scope.Configuration.Output.Format, response.Data);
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
