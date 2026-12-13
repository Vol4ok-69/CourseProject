using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Errors;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Common;
using Spectre.Console.Cli;

namespace NetScope.Cli.Commands.Bot;

public abstract class BotNotificationsToggleCommandBase : AsyncCommand<BotCommandSettings>
{
    private readonly CliApiClientFactory _clientFactory;

    protected BotNotificationsToggleCommandBase(CliApiClientFactory clientFactory)
    {
        _clientFactory = clientFactory;
    }

    protected abstract bool IsEnabled { get; }

    protected abstract string SuccessMessage { get; }

    public override async Task<int> ExecuteAsync(
        CommandContext context,
        BotCommandSettings settings,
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
            var requestUri = new Uri(scope.BaseUri, "api/auth/me/bot/notifications").AbsoluteUri;

            using var body = JsonContent.Create(new UpdateBotNotificationsDto { IsEnabled = IsEnabled });

            var response = await scope.ApiClient.SendAsync<BotAccountStatusDto>(
                HttpMethod.Put,
                requestUri,
                body,
                cancellationToken);

            if (!response.IsSuccess)
            {
                Console.Error.WriteLine(response.Error?.GetMessage() ?? "Не удалось обновить настройку уведомлений Bot.");
                return response.Error is not null
                    ? ApiErrorMapper.Map(response.Error)
                    : ExitCodes.ApiError;
            }

            if (response.StatusCode != HttpStatusCode.OK || response.Data is null)
            {
                Console.Error.WriteLine("Не удалось обновить настройку уведомлений Bot: неожиданный ответ API.");
                return ExitCodes.ApiError;
            }

            BotOutput.WriteStatus(scope.Configuration.Output.Format, response.Data, SuccessMessage);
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

public sealed class BotNotificationsEnableCommand : BotNotificationsToggleCommandBase
{
    public BotNotificationsEnableCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal BotNotificationsEnableCommand(CliApiClientFactory clientFactory)
        : base(clientFactory)
    {
    }

    protected override bool IsEnabled => true;

    protected override string SuccessMessage => "Уведомления Bot включены.";
}

public sealed class BotNotificationsDisableCommand : BotNotificationsToggleCommandBase
{
    public BotNotificationsDisableCommand()
        : this(new CliApiClientFactory())
    {
    }

    internal BotNotificationsDisableCommand(CliApiClientFactory clientFactory)
        : base(clientFactory)
    {
    }

    protected override bool IsEnabled => false;

    protected override string SuccessMessage => "Уведомления Bot отключены.";
}
