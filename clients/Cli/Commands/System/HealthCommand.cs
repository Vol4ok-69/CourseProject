
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.System;

public sealed class HealthCommand : AsyncCommand<HealthCommandSettings>
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    public override async Task<int> ExecuteAsync(CommandContext context, HealthCommandSettings settings, CancellationToken cancellationToken)
    {
        if (!ApiUrlResolver.TryResolve(settings.ApiUrl, out var baseUri, out var error))
        {
            Console.Error.WriteLine(error);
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

            if (response.StatusCode == global::System.Net.HttpStatusCode.OK)
            {
                Console.WriteLine($"API is healthy (HTTP {(int)response.StatusCode}).");

                return ExitCodes.Success;
            }

            Console.Error.WriteLine($"API health check failed: HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).");

            return ExitCodes.ApiError;
        }
        catch (HttpRequestException exception)
        {
            Console.Error.WriteLine($"API request failed: {exception.Message}");
            return ExitCodes.ApiError;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Console.Error.WriteLine($"API request timed out after {RequestTimeout.TotalSeconds} seconds.");

            return ExitCodes.ApiError;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ExitCodes.Interrupted;
        }
    }
}
