
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using NetScope.Cli.Configuration;
using Spectre.Console.Cli;
using System.Text.Json;

namespace NetScope.Cli.Commands.System;

public sealed class HealthCommand : AsyncCommand<HealthCommandSettings>
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    public override async Task<int> ExecuteAsync(CommandContext context, HealthCommandSettings settings, CancellationToken cancellationToken)
    {
        if (!ConfigurationLoader.TryLoad(
                settings.ApiUrl,
                settings.OutputFormat,
                out var configuration,
                out var configurationError))
        {
            Console.Error.WriteLine(configurationError);
            return ExitCodes.InvalidArguments;
        }

        if (!ApiUrlResolver.TryResolve(
                configuration.Api.BaseUrl,
                out var baseUri,
                out var urlError))
        {
            Console.Error.WriteLine(urlError);
            return ExitCodes.InvalidArguments;
        }

        var healthUri = ApiUrlResolver.CreateHealthUri(baseUri!);

        using var httpClient = new HttpClient
        {
            Timeout = RequestTimeout
        };

        try
        {
            using var response = await httpClient.GetAsync(healthUri, cancellationToken);

            var isHealthy = response.StatusCode == global::System.Net.HttpStatusCode.OK;

            WriteResult(configuration.Output.Format, isHealthy, (int)response.StatusCode, response.ReasonPhrase);

            return isHealthy ? ExitCodes.Success : ExitCodes.ApiError;
        }
        catch (HttpRequestException exception)
        {
            WriteResult(configuration.Output.Format, false, null, exception.Message);

            return ExitCodes.ApiError;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            WriteResult(configuration.Output.Format, false, null, $"API request timed out after {RequestTimeout.TotalSeconds} seconds.");

            return ExitCodes.ApiError;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ExitCodes.Interrupted;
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

            Console.WriteLine(JsonSerializer.Serialize(result));
            return;
        }

        if (isHealthy)
        {
            Console.WriteLine($"API is healthy (HTTP {statusCode}).");
            return;
        }

        Console.Error.WriteLine(statusCode is null
            ? $"API request failed: {message}"
            : $"API health check failed: HTTP {statusCode} ({message}).");
    }
}
