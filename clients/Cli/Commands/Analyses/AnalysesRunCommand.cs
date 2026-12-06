using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed class AnalysesRunCommand : AsyncCommand<AnalysesRunCommandSettings>
{
    private static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions IgnoreNullJsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly CliApiClientFactory _clientFactory;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;

    public AnalysesRunCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AnalysesRunCommand(
        CliApiClientFactory clientFactory,
        Func<TimeSpan, CancellationToken, Task>? delayAsync = null)
    {
        _clientFactory = clientFactory;
        _delayAsync = delayAsync ?? Task.Delay;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AnalysesRunCommandSettings settings,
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

        if (settings.Short && settings.Full)
        {
            Console.Error.WriteLine("Опции --short и --full нельзя использовать вместе.");
            return ExitCodes.InvalidArguments;
        }

        if (!settings.Wait && (settings.Short || settings.Full))
        {
            Console.Error.WriteLine("Опции --short и --full можно использовать только с --wait.");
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

            if (settings.CommitId is not null)
            {
                return await ExecuteCommitRunAsync(scope, settings, settings.CommitId, cancellationToken);
            }

            var requestUri = new Uri(scope.BaseUri, $"api/projects/{SelectorPath.Encode(settings.ProjectId)}/analyses").AbsoluteUri;

            using var content = JsonContent.Create(new CreateProjectAnalysisDto(), options: IgnoreNullJsonOptions);
            var response = await scope.ApiClient.SendAsync<AnalysisDto>(
                HttpMethod.Post,
                requestUri,
                content,
                cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось запустить анализ.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.Accepted || response.Data?.Id is null or <= 0)
            {
                Console.Error.WriteLine("Не удалось запустить анализ: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            var analysisId = response.Data.Id.Value;

            if (!settings.Wait)
            {
                AnalysisOutput.Write(scope.Configuration.Output.Format, response.Data, full: false);
                return ExitCodes.Success;
            }

            if (!TryValidateLocationUri(scope.BaseUri, response.Location, settings.ProjectId, analysisId))
            {
                Console.Error.WriteLine("Не удалось получить статус анализа: отсутствует или недопустимый заголовок Location.");
                return ExitCodes.ApiError;
            }

            var pollUri = new Uri(scope.BaseUri, $"api/projects/{SelectorPath.Encode(settings.ProjectId)}/analyses/{analysisId}").AbsoluteUri;

            while (true)
            {
                await _delayAsync(DefaultPollInterval, cancellationToken);

                var pollResponse = await scope.ApiClient.SendAsync<AnalysisDto>(
                    HttpMethod.Get,
                    pollUri,
                    cancellationToken: cancellationToken);

                if (!pollResponse.IsSuccess)
                {
                    Console.Error.WriteLine(pollResponse.Error?.GetMessage() ?? "Не удалось получить статус анализа.");
                    return pollResponse.Error is not null
                        ? ApiErrorMapper.Map(pollResponse.Error)
                        : ExitCodes.ApiError;
                }

                if (pollResponse.StatusCode != HttpStatusCode.OK || pollResponse.Data is null)
                {
                    Console.Error.WriteLine("Не удалось получить статус анализа: неожиданный ответ API.");
                    return ExitCodes.ApiError;
                }

                var current = pollResponse.Data;

                if (current.Id != analysisId)
                {
                    Console.Error.WriteLine("Не удалось получить статус анализа: ID анализа в ответе не совпадает.");
                    return ExitCodes.ApiError;
                }

                if (current.Status == AnalysisStatus.Completed)
                {
                    AnalysisOutput.Write(scope.Configuration.Output.Format, current, settings.Full);
                    return ExitCodes.Success;
                }

                if (current.Status == AnalysisStatus.Failed)
                {
                    if (!string.IsNullOrWhiteSpace(current.ErrorMessage))
                    {
                        Console.Error.WriteLine($"Анализ завершился ошибкой: {current.ErrorMessage}");
                    }
                    else
                    {
                        Console.Error.WriteLine("Analysis failed.");
                    }

                    AnalysisOutput.Write(scope.Configuration.Output.Format, current, settings.Full);
                    return ExitCodes.AnalysisFailed;
                }

                if (current.Status is not (AnalysisStatus.Pending or AnalysisStatus.Running))
                {
                    Console.Error.WriteLine("Анализ вернул неизвестный статус.");
                    return ExitCodes.ApiError;
                }
            }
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

    private static bool TryValidateLocationUri(Uri baseUri, string? location, string projectSelector, int analysisId)
    {
        if (string.IsNullOrWhiteSpace(location))
        {
            return false;
        }

        if (!Uri.TryCreate(location.Trim(), UriKind.RelativeOrAbsolute, out var parsed))
        {
            return false;
        }

        var resolved = parsed.IsAbsoluteUri ? parsed : new Uri(baseUri, parsed);

        if (!string.Equals(resolved.Scheme, baseUri.Scheme, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(resolved.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase) ||
            resolved.Port != baseUri.Port)
        {
            return false;
        }

        if (!string.IsNullOrEmpty(resolved.UserInfo) ||
            !string.IsNullOrEmpty(resolved.Query) ||
            !string.IsNullOrEmpty(resolved.Fragment))
        {
            return false;
        }

        var basePath = baseUri.AbsolutePath.TrimEnd('/');
        var prefix = $"{basePath}/api/projects/";
        var suffix = $"/analyses/{analysisId}";
        var path = resolved.AbsolutePath;

        if (!path.StartsWith(prefix, StringComparison.Ordinal) ||
            !path.EndsWith(suffix, StringComparison.Ordinal))
        {
            return false;
        }

        var projectSegment = path[prefix.Length..^suffix.Length];
        if (projectSegment.Length == 0 || projectSegment.Contains('/'))
        {
            return false;
        }

        if (int.TryParse(projectSelector.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var selectorId))
        {
            return int.TryParse(projectSegment, NumberStyles.None, CultureInfo.InvariantCulture, out var locationId)
                && locationId == selectorId;
        }

        // Backend подставляет числовой ID проекта в Location даже для строкового селектора.
        return int.TryParse(projectSegment, NumberStyles.None, CultureInfo.InvariantCulture, out var resolvedProjectId)
            && resolvedProjectId > 0;
    }

    private async Task<int> ExecuteCommitRunAsync(
        CliApiClientScope scope,
        AnalysesRunCommandSettings settings,
        string commitSelector,
        CancellationToken cancellationToken)
    {
        var requestUri = new Uri(
            scope.BaseUri,
            $"api/projects/{SelectorPath.Encode(settings.ProjectId)}/commits/{SelectorPath.Encode(commitSelector)}/analyses").AbsoluteUri;

        var response = await scope.ApiClient.SendAsync<AnalysisDto>(
            HttpMethod.Post,
            requestUri,
            cancellationToken: cancellationToken);

        if (!response.IsSuccess)
        {
            Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось запустить анализ коммита.");
            return response.Error is not null
                ? ApiErrorMapper.Map(response.Error)
                : ExitCodes.ApiError;
        }

        if (response.StatusCode != HttpStatusCode.Accepted || response.Data is null)
        {
            Console.Error.WriteLine("Не удалось запустить анализ коммита: неожиданный ответ API.");
            return ExitCodes.ApiError;
        }

        var analysis = response.Data;

        if (analysis.Id is null or <= 0)
        {
            Console.Error.WriteLine("Не удалось запустить анализ коммита: API вернул недопустимый ID анализа.");
            return ExitCodes.ApiError;
        }

        if (!settings.Wait)
        {
            AnalysisOutput.Write(scope.Configuration.Output.Format, analysis, full: false);
            return ExitCodes.Success;
        }

        var pollUri = new Uri(
            scope.BaseUri,
            $"api/projects/{SelectorPath.Encode(settings.ProjectId)}/commits/{SelectorPath.Encode(commitSelector)}/analyses/{analysis.Id.Value}").AbsoluteUri;

        var current = analysis;

        while (true)
        {
            switch (current.Status)
            {
                case AnalysisStatus.Completed:
                    AnalysisOutput.Write(scope.Configuration.Output.Format, current, settings.Full);
                    return ExitCodes.Success;

                case AnalysisStatus.Failed:
                    AnalysisOutput.Write(scope.Configuration.Output.Format, current, settings.Full);
                    return ExitCodes.AnalysisFailed;

                case AnalysisStatus.Pending:
                case AnalysisStatus.Running:
                    await _delayAsync(DefaultPollInterval, cancellationToken);
                    break;

                default:
                    Console.Error.WriteLine($"API вернул неизвестный статус анализа: '{current.Status}'.");
                    return ExitCodes.ApiError;
            }

            var pollResponse = await scope.ApiClient.SendAsync<AnalysisDto>(
                HttpMethod.Get,
                pollUri,
                cancellationToken: cancellationToken);

            if (!pollResponse.IsSuccess)
            {
                Console.Error.WriteLine(pollResponse.Error?.GetMessage() ?? "Не удалось получить статус анализа.");
                return pollResponse.Error is not null
                    ? ApiErrorMapper.Map(pollResponse.Error)
                    : ExitCodes.ApiError;
            }

            if (pollResponse.StatusCode != HttpStatusCode.OK || pollResponse.Data is null)
            {
                Console.Error.WriteLine("Не удалось получить статус анализа: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            if (pollResponse.Data.Id != analysis.Id)
            {
                Console.Error.WriteLine($"API вернул несовпадающий ID анализа: ожидался {analysis.Id}, получен {pollResponse.Data.Id?.ToString() ?? "null"}.");
                return ExitCodes.ApiError;
            }

            current = pollResponse.Data;
        }
    }
}
