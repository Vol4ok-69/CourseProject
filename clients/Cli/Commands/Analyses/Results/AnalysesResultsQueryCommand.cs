using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses.Results;

public sealed class AnalysesResultsQueryCommand : AsyncCommand<AnalysesResultsQueryCommandSettings>
{
    private static readonly HttpMethod QueryMethod = new("QUERY");

    private static readonly JsonSerializerOptions QueryBodyOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly CliApiClientFactory _clientFactory;

    public AnalysesResultsQueryCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AnalysesResultsQueryCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AnalysesResultsQueryCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (settings.AnalysisId <= 0)
        {
            Console.Error.WriteLine("ID анализа должен быть положительным целым числом.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.Page is not null && settings.Page < 1)
        {
            Console.Error.WriteLine("Номер страницы должен быть больше или равен 1.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.PageSize is not null && settings.PageSize < 1)
        {
            Console.Error.WriteLine("Размер страницы должен быть больше или равен 1.");
            return ExitCodes.InvalidArguments;
        }

        List<Severity>? severities = null;

        if (!string.IsNullOrWhiteSpace(settings.Severities))
        {
            severities = [];

            foreach (var part in settings.Severities.Split(
                ',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (int.TryParse(part, out _) ||
                    !Enum.TryParse<Severity>(part, ignoreCase: true, out var severity) ||
                    !Enum.IsDefined(severity))
                {
                    Console.Error.WriteLine("Значение --severity должно быть одним из: Info, Warning, Error, Critical.");
                    return ExitCodes.InvalidArguments;
                }

                severities.Add(severity);
            }

            if (severities.Count == 0)
            {
                Console.Error.WriteLine("Значение --severity должно быть одним из: Info, Warning, Error, Critical.");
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

            var query = new AnalysisResultsQueryDto
            {
                Severities = severities,
                SortBy = settings.SortBy,
                SortOrder = settings.SortOrder,
                Page = settings.Page,
                PageSize = settings.PageSize
            };

            using var body = new StringContent(
                JsonSerializer.Serialize(query, QueryBodyOptions),
                Encoding.UTF8,
                "application/json");

            var requestUri = new Uri(
                scope.BaseUri,
                $"api/analyses/{settings.AnalysisId}/results").AbsoluteUri;

            var response = await scope.ApiClient.SendAsync<AnalysisResultDtoPagedResultDto>(
                QueryMethod,
                requestUri,
                body,
                cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось получить результаты анализа.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Не удалось получить результаты анализа: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            AnalysisResultOutput.WriteList(scope.Configuration.Output.Format, response.Data);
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