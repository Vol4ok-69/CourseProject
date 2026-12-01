using System.Net;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Auth;

public sealed class StatusCommand : AsyncCommand<AuthCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public StatusCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal StatusCommand(CliApiClientFactory clientFactory)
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

            if (response.IsSuccess && response.StatusCode == HttpStatusCode.OK)
            {
                if (response.Data is null)
                {
                    Console.Error.WriteLine("Failed to verify authentication status: server returned an empty profile.");
                    return ExitCodes.ApiError;
                }

                Console.WriteLine($"Authenticated as {response.Data.Username}.");
                return ExitCodes.Success;
            }

            if (response.Error?.StatusCode == HttpStatusCode.Unauthorized)
            {
                Console.Error.WriteLine("Session token is invalid or expired. Please sign in again with 'netscope auth login <USERNAME>'.");
                return ExitCodes.AuthenticationFailed;
            }

            if (response.Error?.StatusCode == HttpStatusCode.Forbidden)
            {
                Console.Error.WriteLine("Access forbidden.");
                return ExitCodes.Forbidden;
            }

            Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to verify authentication status.");
            return response.Error is not null
                ? ApiErrorMapper.Map(response.Error)
                : ExitCodes.ApiError;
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
