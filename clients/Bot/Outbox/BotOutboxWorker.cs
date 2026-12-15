using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NetScope.Bot.Api;
using NetScope.Bot.Api.Contracts;
using NetScope.Bot.Configuration;
using NetScope.Bot.Telegram;

namespace NetScope.Bot.Outbox;

/// <summary>
/// Фоновый обработчик исходящей очереди уведомлений NetScope Backend Outbox.
/// </summary>
public sealed class BotOutboxWorker : BackgroundService
{
    private const int MaxRetryErrorLength = 450;

    private readonly INetScopeBackendClient _backendClient;
    private readonly ITelegramMessageSender _messageSender;
    private readonly BotClientOptions _options;
    private readonly ILogger<BotOutboxWorker> _logger;

    public BotOutboxWorker(
        INetScopeBackendClient backendClient,
        ITelegramMessageSender messageSender,
        BotClientOptions options,
        ILogger<BotOutboxWorker> logger)
    {
        _backendClient = backendClient ?? throw new ArgumentNullException(nameof(backendClient));
        _messageSender = messageSender ?? throw new ArgumentNullException(nameof(messageSender));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Запущен обработчик Outbox уведомлений Bot (PollInterval={PollIntervalSeconds}s, BatchSize={BatchSize}).",
            _options.OutboxPollIntervalSeconds,
            _options.OutboxBatchSize);

        var interval = TimeSpan.FromSeconds(_options.OutboxPollIntervalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Непредвиденная ошибка в цикле обработки Outbox уведомлений Bot.");
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }

        _logger.LogInformation("Обработчик Outbox уведомлений Bot остановлен.");
    }

    /// <summary>
    /// Запрашивает одну пачку уведомлений у Backend и последовательно обрабатывает каждый элемент,
    /// изолируя сбои отдельных сообщений.
    /// </summary>
    public async Task<int> ProcessBatchAsync(CancellationToken cancellationToken = default)
    {
        var claimResult = await _backendClient.ClaimNotificationsAsync(_options.OutboxBatchSize, cancellationToken);
        if (!claimResult.IsSuccess)
        {
            _logger.LogWarning(
                "Не удалось получить уведомления из Outbox (StatusCode={StatusCode}, ErrorCode={ErrorCode}).",
                (int)claimResult.Error!.StatusCode,
                claimResult.Error.Code);
            return 0;
        }

        var items = claimResult.Value?.Items;
        if (items is null || items.Count == 0)
        {
            return 0;
        }

        var processedCount = 0;

        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await ProcessSingleItemAsync(item, cancellationToken);
                processedCount++;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Ошибка при обработке элемента Outbox (NotificationId={NotificationId}). Остальные уведомления в пакете продолжат обработку.",
                    item.Id);
            }
        }

        return processedCount;
    }

    private async Task ProcessSingleItemAsync(ClaimedBotNotificationDto item, CancellationToken cancellationToken)
    {
        if (!item.Id.HasValue || item.Id.Value <= 0 || !item.ClaimToken.HasValue || item.ClaimToken.Value == Guid.Empty)
        {
            _logger.LogWarning(
                "Получено некорректное уведомление Outbox без валидного Id или ClaimToken (Id={NotificationId}).",
                item.Id);
            return;
        }

        var notificationId = item.Id.Value;
        var claimToken = item.ClaimToken.Value;

        if (!item.BotChatId.HasValue || item.BotChatId.Value == 0)
        {
            _logger.LogWarning("Уведомление Outbox {NotificationId} не содержит корректного BotChatId.", notificationId);
            await SafeRetryAsync(notificationId, claimToken, "Некорректный идентификатор чата получателя.", cancellationToken);
            return;
        }

        var parseResult = NotificationPayloadParser.Parse(item);
        if (!parseResult.IsSuccess)
        {
            _logger.LogWarning(
                "Ошибка разбора Payload уведомления Outbox (NotificationId={NotificationId}, Reason={Reason}).",
                notificationId,
                parseResult.ErrorReason);
            await SafeRetryAsync(notificationId, claimToken, parseResult.ErrorReason ?? "Некорректный Payload уведомления.", cancellationToken);
            return;
        }

        var parsedNotification = parseResult.Notification!;
        var formattedMessage = NotificationMessageFormatter.Format(parsedNotification);
        var replyMarkup = NotificationMessageFormatter.BuildReplyMarkup(parsedNotification);

        try
        {
            await _messageSender.SendMessageAsync(
                item.BotChatId.Value,
                formattedMessage,
                replyMarkup,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            var safeError = FormatSafeDeliveryError(ex);
            _logger.LogWarning(
                "Не удалось отправить уведомление Outbox (NotificationId={NotificationId}, ChatId={ChatId}, Attempts={Attempts}, Error={Error}).",
                notificationId,
                item.BotChatId.Value,
                item.Attempts,
                safeError);

            await SafeRetryAsync(notificationId, claimToken, safeError, cancellationToken);
            return;
        }

        var ackResult = await _backendClient.AckNotificationAsync(notificationId, claimToken, cancellationToken);
        if (!ackResult.IsSuccess)
        {
            _logger.LogWarning(
                "Уведомление {NotificationId} отправлено пользователю, но ACK завершился ошибкой (StatusCode={StatusCode}, ErrorCode={ErrorCode}).",
                notificationId,
                (int)ackResult.Error!.StatusCode,
                ackResult.Error.Code);
            return;
        }

        _logger.LogInformation(
            "Уведомление Outbox успешно доставлено и подтверждено (NotificationId={NotificationId}, Type={NotificationType}).",
            notificationId,
            item.NotificationType);
    }

    private async Task SafeRetryAsync(
        int notificationId,
        Guid claimToken,
        string errorReason,
        CancellationToken cancellationToken)
    {
        var truncatedError = errorReason.Length > MaxRetryErrorLength
            ? errorReason[..MaxRetryErrorLength]
            : errorReason;

        var retryResult = await _backendClient.RetryNotificationAsync(
            notificationId,
            claimToken,
            truncatedError,
            cancellationToken);

        if (!retryResult.IsSuccess)
        {
            _logger.LogWarning(
                "Не удалось отправить Retry для уведомления {NotificationId} (StatusCode={StatusCode}, ErrorCode={ErrorCode}).",
                notificationId,
                (int)retryResult.Error!.StatusCode,
                retryResult.Error.Code);
        }
    }

    private static string FormatSafeDeliveryError(Exception ex)
    {
        var typeName = ex.GetType().Name;
        var rawMessage = ex.Message;

        if (string.IsNullOrWhiteSpace(rawMessage))
        {
            return $"Ошибка отправки Telegram ({typeName}).";
        }

        var sanitized = rawMessage.Replace("\r", " ").Replace("\n", " ").Trim();
        if (sanitized.Contains("bot", StringComparison.OrdinalIgnoreCase) && sanitized.Contains(':'))
        {
            return $"Ошибка отправки Telegram API ({typeName}).";
        }

        return sanitized.Length > MaxRetryErrorLength
            ? sanitized[..MaxRetryErrorLength]
            : sanitized;
    }
}
