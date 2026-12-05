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
            Console.Error.WriteLine("Project selector must not be empty and must be a positive ID when numeric.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.CommitId is not null && !SelectorPath.IsValid(settings.CommitId))
        {
            Console.Error.WriteLine("Commit selector must not be empty and must be a positive ID when numeric.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.AnalysisId <= 0)
        {
            Console.Error.WriteLine("Analysis ID must be a positive integer.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.Short && settings.Full)
        {
            Console.Error.WriteLine("Options --short and --full cannot be used together.");
            return ExitCodes.InvalidArguments;
        }

        try
        {
            var clientResult = await _clientFactory.CreateAuthenticatedAsync(settings, cancellationToken: cancellationToken);

            if (!clientResult.IsSuccess)
            {
                if (clientResult.ExitCode == ExitCodes.AuthenticationFailed)
                {
                    Console.Error.WriteLine("Not signed in. Run 'netscope auth login <USERNAME>' first.");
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
                Console.Error.WriteLine("Options --short and --full cannot be used with --output json.");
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
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to retrieve analysis.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Failed to retrieve analysis: unexpected API response.");
                return ExitCodes.ApiError;
            }

            AnalysisOutput.Write(scope.Configuration.Output.Format, response.Data, settings.Full);
            return ExitCodes.Success;
        }
        catch (HttpRequestException)
        {
            Console.Error.WriteLine("Unable to connect to the API. Check the API URL and network connection.");
            return ExitCodes.ApiError;
        }
        catch (JsonException)
        {
            Console.Error.WriteLine("API returned an invalid response format.");
            return ExitCodes.ApiError;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ExitCodes.Interrupted;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("API request timed out.");
            return ExitCodes.ApiError;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("An unexpected error occurred while executing the command.");
            return ExitCodes.UnexpectedError;
        }
    }
}
