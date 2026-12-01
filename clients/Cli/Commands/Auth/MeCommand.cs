using System.Net;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Auth;

public sealed class MeCommand : AsyncCommand<AuthCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public MeCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal MeCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AuthCommandSettings settings,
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
            var requestUri = new Uri(scope.BaseUri, "api/auth/me").AbsoluteUri;

            var response = await scope.ApiClient.SendAsync<UserDto>(
                HttpMethod.Get,
                requestUri,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess || response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to retrieve user profile.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            WriteUser(scope.Configuration.Output.Format, response.Data);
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

    private static void WriteUser(string outputFormat, UserDto user)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(JsonSerializer.Serialize(user));
            return;
        }

        var table = new Table()
            .AddColumn("Id")
            .AddColumn("Username")
            .AddColumn("RoleId")
            .AddColumn("RoleName");

        table.AddRow(
            user.Id?.ToString() ?? string.Empty,
            user.Username ?? string.Empty,
            user.RoleId?.ToString() ?? string.Empty,
            user.RoleName ?? string.Empty);

        AnsiConsole.Write(table);
    }
}
