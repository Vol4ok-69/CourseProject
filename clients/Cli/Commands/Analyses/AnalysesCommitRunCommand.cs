using System.Net;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed class AnalysesCommitRunCommand : AsyncCommand<AnalysesCommitRunCommandSettings>
{
    private static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(10);

    private readonly CliApiClientFactory _clientFactory;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;

    public AnalysesCommitRunCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AnalysesCommitRunCommand(
        CliApiClientFactory clientFactory,
        Func<TimeSpan, CancellationToken, Task>? delayAsync = null)
    {
        _clientFactory = clientFactory;
        _delayAsync = delayAsync ?? Task.Delay;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AnalysesCommitRunCommandSettings settings,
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

        if (settings.Short && settings.Full)
        {
            Console.Error.WriteLine("Options --short and --full cannot be used together.");
            return ExitCodes.InvalidArguments;
        }

        if (!settings.Wait && (settings.Short || settings.Full))
        {
            Console.Error.WriteLine("Options --short and --full can only be used with --wait.");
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
                $"api/projects/{settings.ProjectId}/commits/{settings.CommitId}/analyses").AbsoluteUri;

            var response = await scope.ApiClient.SendAsync<AnalysisDto>(
                HttpMethod.Post,
                requestUri,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to start commit analysis.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.Accepted || response.Data is null)
            {
                Console.Error.WriteLine("Failed to start commit analysis: unexpected API response.");
                return ExitCodes.ApiError;
            }

            var analysis = response.Data;

            if (analysis.Id is null or <= 0)
            {
                Console.Error.WriteLine("Failed to start commit analysis: API returned an invalid analysis ID.");
                return ExitCodes.ApiError;
            }

            if (!settings.Wait)
            {
                AnalysisOutput.Write(scope.Configuration.Output.Format, analysis, full: false);
                return ExitCodes.Success;
            }

            var pollUri = new Uri(
                scope.BaseUri,
                $"api/projects/{settings.ProjectId}/commits/{settings.CommitId}/analyses/{analysis.Id.Value}").AbsoluteUri;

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
                        Console.Error.WriteLine($"API returned an unknown analysis status: '{current.Status}'.");
                        return ExitCodes.ApiError;
                }

                var pollResponse = await scope.ApiClient.SendAsync<AnalysisDto>(
                    HttpMethod.Get,
                    pollUri,
                    cancellationToken: cancellationToken);

                if (!pollResponse.IsSuccess)
                {
                    Console.Error.WriteLine(pollResponse.Error?.GetMessage() ?? "Failed to retrieve analysis status.");
                    return pollResponse.Error is not null
                        ? ApiErrorMapper.Map(pollResponse.Error)
                        : ExitCodes.ApiError;
                }

                if (pollResponse.StatusCode != HttpStatusCode.OK || pollResponse.Data is null)
                {
                    Console.Error.WriteLine("Failed to retrieve analysis status: unexpected API response.");
                    return ExitCodes.ApiError;
                }

                if (pollResponse.Data.Id != analysis.Id)
                {
                    Console.Error.WriteLine($"API returned mismatched analysis ID: expected {analysis.Id}, got {pollResponse.Data.Id?.ToString() ?? "null"}.");
                    return ExitCodes.ApiError;
                }

                current = pollResponse.Data;
            }
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Operation was cancelled.");
            return ExitCodes.ApiError;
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
