using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Admin.Users;

public sealed class AdminUsersRoleSetCommand : AsyncCommand<AdminUsersRoleSetCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public AdminUsersRoleSetCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AdminUsersRoleSetCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AdminUsersRoleSetCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (settings.Id <= 0)
        {
            Console.Error.WriteLine("ID пользователя должен быть положительным целым числом.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.RoleId <= 0)
        {
            Console.Error.WriteLine("ID роли должен быть положительным целым числом.");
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
            var requestUri = new Uri(scope.BaseUri, $"api/admin/users/{settings.Id}/role").AbsoluteUri;
            var payload = new UpdateUserRoleDto { RoleId = settings.RoleId };

            using var content = JsonContent.Create(payload);
            var response = await scope.ApiClient.SendAsync<UserDto>(
                HttpMethod.Put,
                requestUri,
                content,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось обновить роль пользователя.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Не удалось обновить роль пользователя: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            AdminUserOutput.Write(scope.Configuration.Output.Format, response.Data);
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
