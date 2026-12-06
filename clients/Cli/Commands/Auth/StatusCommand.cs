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
                    Console.Error.WriteLine("Вы не вошли в систему. Сначала выполните 'netscope auth login <USERNAME>'.");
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
                    Console.Error.WriteLine("Не удалось проверить состояние аутентификации: сервер вернул пустой профиль.");
                    return ExitCodes.ApiError;
                }

                Console.WriteLine($"Вы авторизованы как {response.Data.Username}.");
                return ExitCodes.Success;
            }

            if (response.Error?.StatusCode == HttpStatusCode.Unauthorized)
            {
                Console.Error.WriteLine("Сессионный токен недействителен или истёк. Выполните повторный вход командой 'netscope auth login <USERNAME>'.");
                return ExitCodes.AuthenticationFailed;
            }

            if (response.Error?.StatusCode == HttpStatusCode.Forbidden)
            {
                Console.Error.WriteLine("Доступ запрещён.");
                return ExitCodes.Forbidden;
            }

            Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось проверить состояние аутентификации.");
            return response.Error is not null
                ? ApiErrorMapper.Map(response.Error)
                : ExitCodes.ApiError;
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
