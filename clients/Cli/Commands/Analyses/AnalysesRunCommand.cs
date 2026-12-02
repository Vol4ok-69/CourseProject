using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Analyses;

public sealed partial class AnalysesRunCommand : AsyncCommand<AnalysesRunCommandSettings>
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
        if (settings.ProjectId <= 0)
        {
            Console.Error.WriteLine("Project ID must be a positive integer.");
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

        if (!TryBuildRequestPayload(settings.Commit, out var payload, out var validationError))
        {
            Console.Error.WriteLine(validationError);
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

            var requestUri = new Uri(scope.BaseUri, $"api/projects/{settings.ProjectId}/analyses").AbsoluteUri;

            using var content = JsonContent.Create(payload, options: IgnoreNullJsonOptions);
            var response = await scope.ApiClient.SendAsync<AnalysisDto>(
                HttpMethod.Post,
                requestUri,
                content,
                cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to start analysis.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.Accepted || response.Data?.Id is null or <= 0)
            {
                Console.Error.WriteLine("Failed to start analysis: unexpected API response.");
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
                Console.Error.WriteLine("Failed to poll analysis status: missing or invalid Location header.");
                return ExitCodes.ApiError;
            }

            var pollUri = new Uri(scope.BaseUri, $"api/projects/{settings.ProjectId}/analyses/{analysisId}").AbsoluteUri;

            while (true)
            {
                await _delayAsync(DefaultPollInterval, cancellationToken);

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

                var current = pollResponse.Data;

                if (current.Id != analysisId)
                {
                    Console.Error.WriteLine("Failed to retrieve analysis status: response analysis ID mismatch.");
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
                        Console.Error.WriteLine($"Analysis failed: {current.ErrorMessage}");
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
                    Console.Error.WriteLine("Analysis returned an unknown status.");
                    return ExitCodes.ApiError;
                }
            }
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

    private static bool TryBuildRequestPayload(
        string? commit,
        out CreateProjectAnalysisDto payload,
        out string? error)
    {
        payload = new CreateProjectAnalysisDto();
        error = null;

        if (commit is null)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(commit))
        {
            error = "Commit value cannot be empty.";
            return false;
        }

        var trimmed = commit.Trim();

        if (int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var commitId))
        {
            if (commitId <= 0)
            {
                error = "Commit ID must be a positive integer.";
                return false;
            }

            payload.CommitId = commitId;
            return true;
        }

        if (CommitHashRegex().IsMatch(trimmed))
        {
            payload.CommitHash = trimmed;
            return true;
        }

        error = "Commit must be a positive integer ID or a 7 to 64 character hexadecimal hash.";
        return false;
    }

    private static bool TryValidateLocationUri(Uri baseUri, string? location, int projectId, int analysisId)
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
        var expectedPath = $"{basePath}/api/projects/{projectId}/analyses/{analysisId}";

        return string.Equals(resolved.AbsolutePath, expectedPath, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"^[0-9a-fA-F]{7,64}$")]
    private static partial Regex CommitHashRegex();
}
