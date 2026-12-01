using System.Net;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.GitHub;

public sealed class GitHubDisconnectCommand : AsyncCommand<GitHubDisconnectCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;
    private readonly IAnsiConsole? _console;

    public GitHubDisconnectCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal GitHubDisconnectCommand(CliApiClientFactory clientFactory, IAnsiConsole? console = null)
    {
        _clientFactory = clientFactory;
        _console = console;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        GitHubDisconnectCommandSettings settings,
        CancellationToken cancellationToken)
    {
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

            if (!settings.Confirm)
            {
                if (_console is null && (Console.IsInputRedirected || Console.IsOutputRedirected || !Environment.UserInteractive))
                {
                    Console.Error.WriteLine("Confirmation is required in non-interactive mode. Pass --yes to confirm.");
                    return ExitCodes.InvalidArguments;
                }

                var targetConsole = _console ?? AnsiConsole.Console;
                if (!targetConsole.Confirm("Disconnect GitHub integration?", defaultValue: false))
                {
                    Console.WriteLine("Operation cancelled.");
                    return ExitCodes.Success;
                }
            }

            var requestUri = new Uri(scope.BaseUri, "api/auth/me/github").AbsoluteUri;

            var response = await scope.ApiClient.SendAsync<GitHubIntegrationStatusDto>(
                HttpMethod.Delete,
                requestUri,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to disconnect GitHub integration.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Failed to disconnect GitHub integration: unexpected API response.");
                return ExitCodes.ApiError;
            }

            GitHubStatusPrinter.Write(scope.Configuration.Output.Format, response.Data);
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
