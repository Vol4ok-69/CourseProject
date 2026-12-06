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

public sealed class LoginCommandSettings : AuthPasswordCommandSettings
{
    [CommandArgument(0, "<USERNAME>")]
    public string Username { get; set; } = string.Empty;
}

public sealed class LoginCommand : AsyncCommand<LoginCommandSettings>
{
    private readonly ITokenStore _tokenStore;
    private readonly CliApiClientFactory _clientFactory;
    private readonly IAnsiConsole? _console;
    private readonly TextReader? _stdinReader;

    public LoginCommand()
        : this(new CredentialCacheTokenStore())
    {
    }

    internal LoginCommand(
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
        LoginCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.Username))
        {
            Console.Error.WriteLine("Имя пользователя обязательно.");
            return ExitCodes.InvalidArguments;
        }

        var passwordResult = PasswordInput.ReadPassword(
            fromStdin: settings.PasswordStdin,
            confirm: false,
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
            var requestUri = new Uri(scope.BaseUri, "api/auth/login").AbsoluteUri;
            var payload = new LoginDto
            {
                Username = settings.Username.Trim(),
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
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Login failed.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (string.IsNullOrWhiteSpace(response.Data?.AccessToken))
            {
                Console.Error.WriteLine("Ошибка входа: сервер не вернул токен доступа.");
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
                Console.Error.WriteLine("Вход выполнен, но не удалось сохранить локальный сеанс в защищённом хранилище токенов.");
                return ExitCodes.UnexpectedError;
            }

            Console.WriteLine("Выполнен вход.");
            return ExitCodes.Success;
        }
        catch (HttpRequestException)
        {
            Console.Error.WriteLine("Не удалось подключиться к API. Проверьте URL API и сетевое подключение.");
            return ExitCodes.ApiError;
        }
        catch (JsonException)
        {
            Console.Error.WriteLine("API вернул недопустимый формат ответа.");
            return ExitCodes.ApiError;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ExitCodes.Interrupted;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Истекло время ожидания запроса к API.");
            return ExitCodes.ApiError;
        }
        catch (Exception)
        {
            Console.Error.WriteLine("При выполнении команды произошла непредвиденная ошибка.");
            return ExitCodes.UnexpectedError;
        }
    }
}
