using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using NetScope.Cli.Security;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Auth;

public sealed class UsernameUpdateCommandSettings : AuthCommandSettings
{
    [CommandArgument(0, "<USERNAME>")]
    public string Username { get; set; } = string.Empty;
}

public sealed class UsernameUpdateCommand : AsyncCommand<UsernameUpdateCommandSettings>
{
    private readonly ITokenStore _tokenStore;
    private readonly CliApiClientFactory _clientFactory;

    public UsernameUpdateCommand()
        : this(new CredentialCacheTokenStore())
    {
    }

    internal UsernameUpdateCommand(ITokenStore tokenStore, CliApiClientFactory? clientFactory = null)
    {
        _tokenStore = tokenStore;
        _clientFactory = clientFactory ?? new CliApiClientFactory(tokenStore);
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        UsernameUpdateCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.Username))
        {
            Console.Error.WriteLine("Username is required.");
            return ExitCodes.InvalidArguments;
        }

        var updatedUsername = settings.Username.Trim();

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
            var requestUri = new Uri(scope.BaseUri, "api/auth/me/username").AbsoluteUri;
            var payload = new ChangeUsernameDto
            {
                Username = updatedUsername
            };

            using var content = JsonContent.Create(payload);
            var response = await scope.ApiClient.SendAsync<AuthResponseDto>(
                HttpMethod.Put,
                requestUri,
                content,
                cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to update username.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                Console.Error.WriteLine("Username update failed: unexpected API response status.");
                return ExitCodes.ApiError;
            }

            if (string.IsNullOrWhiteSpace(response.Data?.AccessToken))
            {
                Console.Error.WriteLine("Username update failed: server did not return an access token.");
                return ExitCodes.ApiError;
            }

            try
            {
                await _tokenStore.SetAsync(response.Data.AccessToken, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                Console.Error.WriteLine("Username updated, but failed to save local session in secure token storage.");
                return ExitCodes.UnexpectedError;
            }

            WriteResult(scope.Configuration.Output.Format, updatedUsername);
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

    private static void WriteResult(string outputFormat, string username)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "updated",
                username
            }));
            return;
        }

        Console.WriteLine($"Username updated to {username}.");
    }
}
