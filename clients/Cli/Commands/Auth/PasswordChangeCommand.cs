using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using NetScope.Cli.Security;
using Spectre.Console;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Auth;

public sealed class PasswordChangeCommand : AsyncCommand<AuthPasswordCommandSettings>
{
    private readonly ITokenStore _tokenStore;
    private readonly CliApiClientFactory _clientFactory;
    private readonly IAnsiConsole? _console;
    private readonly TextReader? _stdinReader;

    public PasswordChangeCommand()
        : this(new CredentialCacheTokenStore())
    {
    }

    internal PasswordChangeCommand(
        ITokenStore tokenStore,
        CliApiClientFactory? clientFactory = null,
        IAnsiConsole? console = null,
        TextReader? stdinReader = null)
    {
        _tokenStore = tokenStore;
        _clientFactory = clientFactory ?? new CliApiClientFactory(tokenStore);
        _console = console;
        _stdinReader = stdinReader;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AuthPasswordCommandSettings settings,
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

            var passwordResult = PasswordInput.ReadPasswordChange(
                fromStdin: settings.PasswordStdin,
                stdinReader: _stdinReader,
                console: _console);

            if (!passwordResult.IsSuccess)
            {
                Console.Error.WriteLine(passwordResult.ErrorMessage);
                return ExitCodes.InvalidArguments;
            }

            var requestUri = new Uri(scope.BaseUri, "api/auth/me/password").AbsoluteUri;
            var payload = new ChangePasswordDto
            {
                CurrentPassword = passwordResult.CurrentPassword!,
                NewPassword = passwordResult.NewPassword!
            };

            using var content = JsonContent.Create(payload);
            var response = await scope.ApiClient.SendAsync<AuthResponseDto>(
                HttpMethod.Put,
                requestUri,
                content,
                cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Failed to update password.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                Console.Error.WriteLine("Password update failed: unexpected API response status.");
                return ExitCodes.ApiError;
            }

            if (string.IsNullOrWhiteSpace(response.Data?.AccessToken))
            {
                Console.Error.WriteLine("Password update failed: server did not return an access token.");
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
                Console.Error.WriteLine("Password updated, but failed to save local session in secure token storage.");
                return ExitCodes.UnexpectedError;
            }

            WriteResult(scope.Configuration.Output.Format);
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

    private static void WriteResult(string outputFormat)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "updated"
            }));
            return;
        }

        Console.WriteLine("Password updated successfully.");
    }
}
