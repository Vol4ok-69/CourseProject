using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetScope.Bot.Commands;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace NetScope.Bot.Telegram;

/// <summary>
/// Фоновый сервис приёма обновлений Telegram Bot API через long polling.
/// </summary>
public sealed class TelegramPollingService : BackgroundService
{
    private readonly ITelegramBotClient _botClient;
    private readonly BotCommandHandler _commandHandler;
    private readonly ITelegramMessageSender _messageSender;
    private readonly ILogger<TelegramPollingService> _logger;

    public TelegramPollingService(
        ITelegramBotClient botClient,
        BotCommandHandler commandHandler,
        ITelegramMessageSender messageSender,
        ILogger<TelegramPollingService> logger)
    {
        _botClient = botClient ?? throw new ArgumentNullException(nameof(botClient));
        _commandHandler = commandHandler ?? throw new ArgumentNullException(nameof(commandHandler));
        _messageSender = messageSender ?? throw new ArgumentNullException(nameof(messageSender));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var receiverOptions = new ReceiverOptions
        {
            AllowedUpdates = [UpdateType.Message],
            DropPendingUpdates = false
        };

        _logger.LogInformation("Запущен polling обновлений Telegram Bot API.");

        try
        {
            _botClient.StartReceiving(
                HandleUpdateAsync,
                HandlePollingErrorAsync,
                receiverOptions,
                stoppingToken);

            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Штатная остановка сервиса.
        }
        finally
        {
            _logger.LogInformation("Polling обновлений Telegram Bot API остановлен.");
        }
    }

    private async Task HandleUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken cancellationToken)
    {
        var message = update.Message;
        if (message?.Text is null || message.From is null)
        {
            return;
        }

        var responseText = await _commandHandler.HandleAsync(
            message.From.Id,
            message.Chat.Id,
            message.From.Username,
            message.Text,
            cancellationToken);

        await _messageSender.SendTextAsync(message.Chat.Id, responseText, cancellationToken);
    }

    private Task HandlePollingErrorAsync(
        ITelegramBotClient botClient,
        Exception exception,
        HandleErrorSource source,
        CancellationToken cancellationToken)
    {
        _logger.LogWarning(
            "Ошибка Telegram Bot polling (Source={Source}, ExceptionType={ExceptionType}): {Message}",
            source,
            exception.GetType().Name,
            exception.Message);

        return Task.CompletedTask;
    }
}
