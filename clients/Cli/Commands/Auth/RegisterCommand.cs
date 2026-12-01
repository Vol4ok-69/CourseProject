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

public sealed class RegisterCommand : AsyncCommand<AuthPasswordCommandSettings>
{
    private readonly ITokenStore _tokenStore;
    private readonly CliApiClientFactory _clientFactory;
    private readonly IAnsiConsole? _console;
    private readonly TextReader? _stdinReader;

    public RegisterCommand()
        : this(new CredentialCacheTokenStore())
    {
    }

    internal RegisterCommand(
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
        var targetConsole = _console ?? AnsiConsole.Console;
        var username = targetConsole.Prompt(new TextPrompt<string>("Username:"));

        if (string.IsNullOrWhiteSpace(username))
        {
            Console.Error.WriteLine("Username cannot be empty.");
            return ExitCodes.InvalidArguments;
        }

        var passwordResult = PasswordInput.ReadPassword(
            fromStdin: settings.PasswordStdin,
            confirm: !settings.PasswordStdin,
            stdinReader: _stdinReader,
            console: _console);

        if (!passwordResult.IsSuccess)
        {
            Console.Error.WriteLine(passwordResult.ErrorMessage);
            return ExitCodes.InvalidArguments;
        }

        try
        {
            var clientResult = await _clientFactory.CreatePublicAsync(settings, cancellationToken: cancellationToken);

            if (!clientResult.IsSuccess)
            {
                Console.Error.WriteLine(clientResult.ErrorMessage);
                return clientResult.ExitCode;
            }

            using var scope = clientResult.Scope!;
            var requestUri = new Uri(scope.BaseUri, "api/auth/register").AbsoluteUri;
            var payload = new RegisterDto
            {
                Username = username.Trim(),
                Password = passwordResult.Password!
            };

            using var content = JsonContent.Create(payload);
            var response = await scope.ApiClient.SendAsync<AuthResponseDto>(
                HttpMethod.Post,
                requestUri,
                content,
                cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Registration failed.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (string.IsNullOrWhiteSpace(response.Data?.AccessToken))
            {
                Console.Error.WriteLine("Registration failed: server did not return an access token.");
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
                Console.Error.WriteLine("Registration succeeded, but failed to save local session in secure token storage.");
                return ExitCodes.UnexpectedError;
            }

            Console.WriteLine("Registration successful. You are now signed in.");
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
