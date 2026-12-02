using System.Net;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed class AnalysesCommitGetCommand : AsyncCommand<AnalysesCommitGetCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public AnalysesCommitGetCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AnalysesCommitGetCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AnalysesCommitGetCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (settings.ProjectId <= 0)
        {
            Console.Error.WriteLine("Project ID must be a positive integer.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.CommitId <= 0)
        {
            Console.Error.WriteLine("Commit ID must be a positive integer.");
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

            var requestUri = new Uri(
                scope.BaseUri,
                $"api/projects/{settings.ProjectId}/commits/{settings.CommitId}/analyses/{settings.AnalysisId}").AbsoluteUri;

            var response = await scope.ApiClient.SendAsync<AnalysisDto>(
                HttpMethod.Get,
                requestUri,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to retrieve commit analysis.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Failed to retrieve commit analysis: unexpected API response.");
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
    }
}
