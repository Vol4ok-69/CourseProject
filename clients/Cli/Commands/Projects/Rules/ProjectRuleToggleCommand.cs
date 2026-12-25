using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Projects.Rules;

public abstract class ProjectRuleToggleCommandBase : AsyncCommand<ProjectRuleToggleCommandSettings>
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly CliApiClientFactory _clientFactory;

    protected ProjectRuleToggleCommandBase(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    protected abstract bool IsEnabled { get; }

    protected abstract string SuccessMessage { get; }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        ProjectRuleToggleCommandSettings settings,
        CancellationToken cancellationToken)
    {
        if (!SelectorPath.IsValid(settings.ProjectId))
        {
            Console.Error.WriteLine("Селектор проекта не должен быть пустым; если указано число, оно должно быть положительным.");
            return ExitCodes.InvalidArguments;
        }

        if (settings.RuleId <= 0)
        {
            Console.Error.WriteLine("ID правила должен быть положительным целым числом.");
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

            var payloadJson = JsonSerializer.Serialize(
                new UpdateProjectRuleDto { IsEnabled = IsEnabled },
                SerializerOptions);

            using var body = new StringContent(
                payloadJson,
                Encoding.UTF8,
                "application/json");

            var requestUri = new Uri(
                scope.BaseUri,
                $"api/projects/{SelectorPath.Encode(settings.ProjectId)}/rules/{settings.RuleId}").AbsoluteUri;

            var response = await scope.ApiClient.SendAsync<ProjectRuleDto>(
                HttpMethod.Put,
                requestUri,
                body,
                cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось изменить состояние правила анализа.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Не удалось изменить состояние правила анализа: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            ProjectRulesOutput.Write(scope.Configuration.Output.Format, response.Data);
            Console.WriteLine(SuccessMessage);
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

public sealed class ProjectRulesEnableCommand : ProjectRuleToggleCommandBase
{
    public ProjectRulesEnableCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal ProjectRulesEnableCommand(CliApiClientFactory clientFactory)
        : base(clientFactory)
    {
    }

    protected override bool IsEnabled => true;

    protected override string SuccessMessage => "Правило включено.";
}

public sealed class ProjectRulesDisableCommand : ProjectRuleToggleCommandBase
{
    public ProjectRulesDisableCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal ProjectRulesDisableCommand(CliApiClientFactory clientFactory)
        : base(clientFactory)
    {
    }

    protected override bool IsEnabled => false;

    protected override string SuccessMessage => "Правило отключено.";
}