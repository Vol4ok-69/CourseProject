using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Projects;

public sealed class ProjectsUpdateCommand : AsyncCommand<ProjectsUpdateCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    public ProjectsUpdateCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal ProjectsUpdateCommand(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ProjectsUpdateCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (!SelectorPath.IsValid(settings.Id))
        {
            Console.Error.WriteLine("Селектор проекта не должен быть пустым; если указано число, оно должно быть положительным.");
            return ExitCodes.InvalidArguments;
        }

        if (string.IsNullOrWhiteSpace(settings.Name))
        {
            Console.Error.WriteLine("Требуется имя проекта (--name).");
            return ExitCodes.InvalidArguments;
        }

        if (string.IsNullOrWhiteSpace(settings.RepoUrl))
        {
            Console.Error.WriteLine("Требуется URL репозитория (--repo-url).");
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
            var requestUri = new Uri(scope.BaseUri, $"api/projects/{SelectorPath.Encode(settings.Id)}").AbsoluteUri;
            var payload = new UpdateProjectDto
            {
                Name = settings.Name.Trim(),
                RepoUrl = settings.RepoUrl.Trim()
            };

            using var content = JsonContent.Create(payload);
            var response = await scope.ApiClient.SendAsync<ProjectDto>(
                HttpMethod.Put,
                requestUri,
                content,
                cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось обновить проект.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Не удалось обновить проект: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            ProjectOutput.WriteProject(scope.Configuration.Output.Format, response.Data);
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
