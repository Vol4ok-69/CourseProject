using System.Net;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Commands.Projects;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Admin.Projects;

public sealed class AdminProjectsListCommand : AsyncCommand<AdminProjectsListCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public AdminProjectsListCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal AdminProjectsListCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        AdminProjectsListCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (settings.OwnerId is <= 0)
        {
            Console.Error.WriteLine("ID владельца должен быть положительным целым числом.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.Page < 1)
        {
            Console.Error.WriteLine("Номер страницы должен быть больше или равен 1.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.PageSize < 1)
        {
            Console.Error.WriteLine("Размер страницы должен быть больше или равен 1.");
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
            var relativePath = settings.OwnerId.HasValue
                ? $"api/projects/owner/{settings.OwnerId.Value}?page={settings.Page}&pageSize={settings.PageSize}"
                : $"api/projects?all=true&page={settings.Page}&pageSize={settings.PageSize}";

            var requestUri = new Uri(scope.BaseUri, relativePath).AbsoluteUri;

            var response = await scope.ApiClient.SendAsync<ProjectDtoPagedResultDto>(
                HttpMethod.Get,
                requestUri,
                cancellationToken: cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось получить проекты.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Не удалось получить проекты: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            ProjectOutput.WritePagedList(scope.Configuration.Output.Format, response.Data);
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
