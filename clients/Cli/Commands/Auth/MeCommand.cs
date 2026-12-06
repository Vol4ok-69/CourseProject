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

            if (!response.IsSuccess || response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось получить профиль пользователя.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            WriteUser(scope.Configuration.Output.Format, response.Data);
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

    private static void WriteUser(string outputFormat, UserDto user)
    {
        if (outputFormat == "json")
        {
            Console.WriteLine(CliJson.Serialize(user));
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
