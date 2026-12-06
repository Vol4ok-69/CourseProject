using System.ComponentModel;
using System.Net;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Projects;

public sealed class ProjectsListCommandSettings : CliCommandSettings
{
    [CommandOption("--page <PAGE>")]
    [Description("Номер страницы (по умолчанию 1).")]
    public int Page { get; init; } = 1;

    [CommandOption("--page-size <PAGE_SIZE>")]
    [Description("Размер страницы (по умолчанию 20, максимум 100).")]
    public int PageSize { get; init; } = 20;
}

public sealed class ProjectsListCommand : AsyncCommand<ProjectsListCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public ProjectsListCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal ProjectsListCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ProjectsListCommandSettings settings,
        CancellationToken cancellationToken)
    {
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
            var requestUri = new Uri(scope.BaseUri, $"api/projects?page={settings.Page}&pageSize={settings.PageSize}").AbsoluteUri;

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
