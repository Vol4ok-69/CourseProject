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
        if (settings.ProjectId <= 0)
        {
            Console.Error.WriteLine("Project ID must be a positive integer.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.CommitId is <= 0)
        {
            Console.Error.WriteLine("Commit ID must be a positive integer.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.Page < 1)
        {
            Console.Error.WriteLine("Page must be greater than or equal to 1.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.PageSize < 1)
        {
            Console.Error.WriteLine("Page size must be greater than or equal to 1.");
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

            if (settings.CommitId.HasValue)
            {
                var commitRequestUri = new Uri(
                    scope.BaseUri,
                    $"api/projects/{settings.ProjectId}/commits/{settings.CommitId.Value}/analyses?page={settings.Page}&pageSize={settings.PageSize}").AbsoluteUri;

                var commitResponse = await scope.ApiClient.SendAsync<AnalysisDtoPagedResultDto>(
                    HttpMethod.Get,
                    commitRequestUri,
                    cancellationToken: cancellationToken);

                if (!commitResponse.IsSuccess)
                {
                    Console.Error.WriteLine(commitResponse.Error?.GetMessage() ?? "Failed to retrieve commit analyses.");
                    return commitResponse.Error is not null
                        ? ApiErrorMapper.Map(commitResponse.Error)
                        : ExitCodes.ApiError;
                }

                if (commitResponse.StatusCode != HttpStatusCode.OK || commitResponse.Data is null)
                {
                    Console.Error.WriteLine("Failed to retrieve commit analyses: unexpected API response.");
                    return ExitCodes.ApiError;
                }

                AnalysisOutput.WriteList(scope.Configuration.Output.Format, commitResponse.Data);
                return ExitCodes.Success;
            }

            var requestUri = new Uri(
                scope.BaseUri,
                $"api/projects/{settings.ProjectId}/analyses?page={settings.Page}&pageSize={settings.PageSize}").AbsoluteUri;

            var response = await scope.ApiClient.SendAsync<AnalysisSummaryDtoPagedResultDto>(
                HttpMethod.Get,
                requestUri,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to retrieve analyses.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Failed to retrieve analyses: unexpected API response.");
                return ExitCodes.ApiError;
            }

            AnalysisOutput.WriteList(scope.Configuration.Output.Format, response.Data);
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
