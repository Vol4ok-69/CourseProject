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
            Console.Error.WriteLine("ID пользователя должен быть положительным целым числом.");
            return ExitCodes.InvalidArguments;
        }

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

            if (!settings.Confirm)
            {
                if (_console is null && (Console.IsInputRedirected || Console.IsOutputRedirected || !Environment.UserInteractive))
                {
                    Console.Error.WriteLine("В неинтерактивном режиме требуется подтверждение. Укажите --yes для подтверждения.");
                    return ExitCodes.InvalidArguments;
                }

                var targetConsole = _console ?? AnsiConsole.Console;
                if (!targetConsole.Confirm($"Удалить пользователя {settings.Id}?", defaultValue: false))
                {
                    Console.WriteLine("Операция отменена.");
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
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось удалить пользователя.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.NoContent)
            {
                Console.Error.WriteLine("Не удалось удалить пользователя: неожиданный ответ API.");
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
                Console.WriteLine($"Пользователь {settings.Id} удалён.");
            }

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
    }
}
