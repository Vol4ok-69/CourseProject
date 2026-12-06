using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using NetScope.Cli.Configuration;
using Spectre.Console.Cli;
using System.Net;
using System.Text.Json;

namespace NetScope.Cli.Commands.System;

public sealed class HealthCommand : AsyncCommand<HealthCommandSettings>
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        HealthCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (!ConfigurationLoader.TryLoad(settings.ApiUrl, settings.OutputFormat, out var configuration, out var configurationError))
        {
            Console.Error.WriteLine(configurationError);
            return ExitCodes.InvalidArguments;
        }

        if (!ApiUrlResolver.TryResolve(configuration.Api.BaseUrl, out var baseUri, out var urlError))
        {
            Console.Error.WriteLine(urlError);
            return ExitCodes.InvalidArguments;
        }

        var healthUri = ApiUrlResolver.CreateHealthUri(baseUri!);

        using var httpClient = ApiClientFactory.Create(baseUri!, RequestTimeout);
        var apiClient = new ApiClient(httpClient);

        try
        {
            var response = await apiClient.SendAsync<string>(HttpMethod.Get, healthUri.AbsoluteUri, cancellationToken: cancellationToken);

            var isHealthy = response.IsSuccess && response.StatusCode == HttpStatusCode.OK;

            var message = response.Error?.GetMessage() ?? response.Data;

            WriteResult(configuration.Output.Format, isHealthy, (int)response.StatusCode, message);

            if (isHealthy)
            {
                return ExitCodes.Success;
            }

            return response.Error is not null
                ? ApiErrorMapper.Map(response.Error)
                : ExitCodes.ApiError;
        }
        catch (HttpRequestException exception)
        {
            WriteResult(configuration.Output.Format, false, null, exception.Message);

            return ExitCodes.ApiError;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ExitCodes.Interrupted;
        }
        catch (OperationCanceledException)
        {
            WriteResult(configuration.Output.Format, false, null, $"Истекло время ожидания запроса к API ({RequestTimeout.TotalSeconds} секунд).");

            return ExitCodes.ApiError;
        }
    }

    private static void WriteResult(string outputFormat, bool isHealthy, int? statusCode, string? message)
    {
        if (outputFormat == "json")
        {
            var result = new
            {
                status = isHealthy ? "healthy" : "unhealthy",
                statusCode,
                message
            };

            Console.WriteLine(CliJson.Serialize(result));
            return;
        }

        if (isHealthy)
        {
            Console.WriteLine($"API работает штатно (HTTP {statusCode}).");
            return;
        }

        Console.Error.WriteLine(statusCode is null
            ? $"Ошибка запроса к API: {message}"
            : $"Проверка работоспособности API завершилась ошибкой: HTTP {statusCode} ({message}).");
    }
}
