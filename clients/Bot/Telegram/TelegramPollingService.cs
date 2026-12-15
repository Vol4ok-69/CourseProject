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
        await RegisterBotCommandsAsync(stoppingToken);

        var receiverOptions = new ReceiverOptions
        {
            AllowedUpdates = [UpdateType.Message, UpdateType.CallbackQuery],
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

    private async Task RegisterBotCommandsAsync(CancellationToken cancellationToken)
    {
        try
        {
            BotCommand[] commands =
            [
                new BotCommand { Command = "start", Description = "Начать работу / привязать аккаунт" },
                new BotCommand { Command = "dashboard", Description = "Сводная статистика" },
                new BotCommand { Command = "projects", Description = "Мои проекты" },
                new BotCommand { Command = "help", Description = "Справка по командам" },
                new BotCommand { Command = "unlink", Description = "Отвязать Telegram-аккаунт" }
            ];

            await _botClient.SetMyCommands(commands, cancellationToken: cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Штатная остановка сервиса.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "Не удалось зарегистрировать меню команд Telegram Bot (ExceptionType={ExceptionType}): {Message}",
                ex.GetType().Name,
                ex.Message);
        }
    }

    private async Task HandleUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken cancellationToken)
    {
        if (update.CallbackQuery is { } callbackQuery)
        {
            await HandleCallbackQueryAsync(callbackQuery, cancellationToken);
            return;
        }

        var message = update.Message;
        if (message?.Text is null || message.From is null)
        {
            return;
        }

        var response = await _commandHandler.HandleCommandAsync(
            message.From.Id,
            message.Chat.Id,
            message.From.Username,
            message.Text,
            cancellationToken);

        await _messageSender.SendMessageAsync(
            message.Chat.Id,
            response.Text,
            response.ReplyMarkup,
            cancellationToken);
    }

    private async Task HandleCallbackQueryAsync(CallbackQuery callbackQuery, CancellationToken cancellationToken)
    {
        string? toast = null;

        try
        {
            var chatId = callbackQuery.Message?.Chat.Id ?? callbackQuery.From.Id;
            var response = await _commandHandler.HandleCallbackAsync(
                callbackQuery.From.Id,
                chatId,
                callbackQuery.From.Username,
                callbackQuery.Data,
                cancellationToken);

            toast = response.CallbackToast;

            if (response.Document is { } document)
            {
                await using var stream = new MemoryStream(document.Content);
                await _messageSender.SendDocumentAsync(
                    chatId,
                    stream,
                    document.FileName,
                    document.Caption,
                    cancellationToken);
            }

            if (!string.IsNullOrWhiteSpace(response.Text))
            {
                if (response.EditExistingMessage && callbackQuery.Message is { } originalMessage)
                {
                    await _messageSender.EditMessageAsync(
                        originalMessage.Chat.Id,
                        originalMessage.MessageId,
                        response.Text,
                        response.ReplyMarkup,
                        cancellationToken);
                }
                else
                {
                    await _messageSender.SendMessageAsync(
                        chatId,
                        response.Text,
                        response.ReplyMarkup,
                        cancellationToken);
                }
            }
        }
        finally
        {
            try
            {
                await _messageSender.AnswerCallbackQueryAsync(callbackQuery.Id, toast, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Штатная остановка сервиса.
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    "Не удалось ответить на CallbackQuery {CallbackQueryId} (ExceptionType={ExceptionType}): {Message}",
                    callbackQuery.Id,
                    ex.GetType().Name,
                    ex.Message);
            }
        }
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
