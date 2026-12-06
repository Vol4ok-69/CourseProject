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
            Console.Error.WriteLine("Имя пользователя обязательно.");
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
                    Console.Error.WriteLine("Вы не вошли в систему. Сначала выполните 'netscope auth login <USERNAME>'.");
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
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось обновить имя пользователя.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK)
            {
                Console.Error.WriteLine("Не удалось обновить имя пользователя: неожиданный статус ответа API.");
                return ExitCodes.ApiError;
            }

            if (string.IsNullOrWhiteSpace(response.Data?.AccessToken))
            {
                Console.Error.WriteLine("Не удалось обновить имя пользователя: сервер не вернул токен доступа.");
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
                Console.Error.WriteLine("Имя пользователя обновлено, но не удалось сохранить локальный сеанс в защищённом хранилище токенов.");
                return ExitCodes.UnexpectedError;
            }

            WriteResult(scope.Configuration.Output.Format, updatedUsername);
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

    private static void WriteResult(string outputFormat, string username)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(new
            {
                status = "updated",
                username
            }));
            return;
        }

        Console.WriteLine($"Имя пользователя обновлено: {username}.");
    }
}
