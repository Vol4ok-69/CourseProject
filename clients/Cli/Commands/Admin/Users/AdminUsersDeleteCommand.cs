using System.Net;
using System.Text.Json;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Admin.Users;

public sealed class AdminUsersDeleteCommand : AsyncCommand<AdminUsersDeleteCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;
    private readonly IAnsiConsole? _console;

    public AdminUsersDeleteCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AdminUsersDeleteCommand(CliApiClientFactory clientFactory, IAnsiConsole? console = null)
    {
        _clientFactory = clientFactory;
        _console = console;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AdminUsersDeleteCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (settings.Id <= 0)
        {
            Console.Error.WriteLine("User ID must be a positive integer.");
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

            if (!settings.Confirm)
            {
                if (_console is null && (Console.IsInputRedirected || Console.IsOutputRedirected || !Environment.UserInteractive))
                {
                    Console.Error.WriteLine("Confirmation is required in non-interactive mode. Pass --yes to confirm.");
                    return ExitCodes.InvalidArguments;
                }

                var targetConsole = _console ?? AnsiConsole.Console;
                if (!targetConsole.Confirm($"Delete user {settings.Id}?", defaultValue: false))
                {
                    Console.WriteLine("Operation cancelled.");
                    return ExitCodes.Success;
                }
            }

            var requestUri = new Uri(scope.BaseUri, $"api/admin/users/{settings.Id}").AbsoluteUri;

            var response = await scope.ApiClient.SendAsync<string>(
                HttpMethod.Delete,
                requestUri,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to delete user.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.NoContent)
            {
                Console.Error.WriteLine("Failed to delete user: unexpected API response.");
                return ExitCodes.ApiError;
            }

            if (scope.Configuration.Output.Format == "json")
            {
                Console.WriteLine(CliJson.Serialize(new
                {
                    status = "deleted",
                    id = settings.Id
                }));
            }
            else
            {
                Console.WriteLine($"User {settings.Id} deleted.");
            }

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
