using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Commits;

public sealed partial class CommitsCreateCommand : AsyncCommand<CommitsCreateCommandSettings>
{
    private static readonly string[] SupportedDateFormats =
    [
        "yyyy-MM-dd'T'HH:mm:ss'Z'",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
        "yyyy-MM-dd'T'HH:mm:sszzz",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz"
    ];

    private readonly CliApiClientFactory _clientFactory;

    public CommitsCreateCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal CommitsCreateCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        CommitsCreateCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (settings.ProjectId <= 0)
        {
            Console.Error.WriteLine("Project ID must be a positive integer.");
            return ExitCodes.InvalidArguments;
        }

        var hash = settings.Hash?.Trim() ?? string.Empty;
        if (!CommitHashRegex().IsMatch(hash))
        {
            Console.Error.WriteLine("Commit hash must be 7 to 64 hexadecimal characters.");
            return ExitCodes.InvalidArguments;
        }

        var dateText = settings.Date ?? string.Empty;
        if (!DateTimeOffset.TryParseExact(
                dateText,
                SupportedDateFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out var commitDate))
        {
            Console.Error.WriteLine("Commit date must be a valid ISO 8601 date/time with an explicit timezone (e.g. Z or +03:00).");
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
            var requestUri = new Uri(scope.BaseUri, $"api/projects/{settings.ProjectId}/commits").AbsoluteUri;
            var payload = new CreateCommitDto
            {
                CommitHash = hash,
                CommitDate = commitDate
            };

            using var content = JsonContent.Create(payload);
            var response = await scope.ApiClient.SendAsync<CommitDto>(
                HttpMethod.Post,
                requestUri,
                content,
                cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to create commit.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.Created || response.Data is null)
            {
                Console.Error.WriteLine("Failed to create commit: unexpected API response.");
                return ExitCodes.ApiError;
            }

            CommitOutput.WriteCommit(scope.Configuration.Output.Format, response.Data);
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

    [GeneratedRegex(@"^[0-9a-fA-F]{7,64}$")]
    private static partial Regex CommitHashRegex();
}
