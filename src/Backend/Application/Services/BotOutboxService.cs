using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Application.Configuration;
using Application.DTOs;
using Application.Exceptions;
using Application.Interfaces.Repositories;
using Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Application.Services;

/// <summary>
/// Прикладной сервис управления исходящей очередью уведомлений Bot (захват, подтверждение доставки и повторная обработка).
/// </summary>
public sealed partial class BotOutboxService
{
    private const int MaxErrorLength = 500;
    private const string RedactedSensitiveErrorMessage = "Ошибка доставки уведомления (детали скрыты по требованиям безопасности).";

    private readonly IBotNotificationRepository _botNotificationRepository;
    private readonly BotOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<BotOutboxService>? _logger;

    /// <summary>
    /// Инициализирует сервис работы с Outbox уведомлениями Bot.
    /// </summary>
    /// <param name="botNotificationRepository">Репозиторий уведомлений Bot Outbox.</param>
    /// <param name="options">Проверенные параметры конфигурации Bot.</param>
    /// <param name="logger">Логгер событий Outbox.</param>
    /// <param name="timeProvider">Провайдер времени (по умолчанию системный UTC).</param>
    public BotOutboxService(
        IBotNotificationRepository botNotificationRepository,
        BotOptions options,
        ILogger<BotOutboxService>? logger = null,
        TimeProvider? timeProvider = null)
    {
        _botNotificationRepository = botNotificationRepository ?? throw new ArgumentNullException(nameof(botNotificationRepository));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Атомарно захватывает пакет готовых уведомлений для активных привязок с включёнными уведомлениями.
    /// </summary>
    /// <param name="batchSize">Желаемый размер пакета (ограничивается серверным максимумом).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Пакет захваченных уведомлений с уникальными токенами аренды и данными получателей.</returns>
    public async Task<ClaimBotNotificationsResponseDto> ClaimBatchAsync(
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var clampedBatchSize = Math.Min(batchSize, _options.NotificationMaxBatchSize);
        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var leaseDuration = TimeSpan.FromSeconds(_options.NotificationLeaseSeconds);

        var records = await _botNotificationRepository.ClaimBatchAsync(
            clampedBatchSize,
            _options.NotificationMaxAttempts,
            leaseDuration,
            utcNow,
            CreateCryptographicClaimToken,
            cancellationToken);

        var items = new List<ClaimedBotNotificationDto>(records.Count);

        foreach (var record in records)
        {
            items.Add(new ClaimedBotNotificationDto
            {
                Id = record.Id,
                NotificationType = record.NotificationType,
                ClaimToken = record.ClaimToken,
                BotUserId = record.BotUserId,
                BotChatId = record.BotChatId,
                Payload = ParsePayloadElement(record.Payload),
                Attempts = record.Attempts,
                CreatedAt = record.CreatedAt,
                LockedUntil = record.LockedUntil
            });

            _logger?.LogInformation(
                "Захвачено уведомление Bot Outbox (NotificationId={NotificationId}, UserId={UserId}, BotUserId={BotUserId}, Attempts={Attempts}, LockedUntil={LockedUntil}).",
                record.Id,
                record.UserId,
                record.BotUserId,
                record.Attempts,
                record.LockedUntil);
        }

        return new ClaimBotNotificationsResponseDto
        {
            Items = items
        };
    }

    /// <summary>
    /// Подтверждает успешную доставку уведомления по его идентификатору и действующему токену аренды.
    /// </summary>
    /// <param name="notificationId">Идентификатор уведомления.</param>
    /// <param name="claimToken">Токен владения арендой.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    public async Task AcknowledgeAsync(
        int notificationId,
        Guid claimToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(notificationId);
        if (claimToken == Guid.Empty)
        {
            throw new ArgumentException("Токен захвата (ClaimToken) не может быть пустым.", nameof(claimToken));
        }

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var outcome = await _botNotificationRepository.AcknowledgeAsync(
            notificationId,
            claimToken,
            utcNow,
            cancellationToken);

        switch (outcome)
        {
            case BotNotificationUpdateResult.Updated:
                _logger?.LogInformation(
                    "Подтверждена доставка уведомления Bot Outbox (NotificationId={NotificationId}, SentAt={SentAt}).",
                    notificationId,
                    utcNow);
                break;

            case BotNotificationUpdateResult.NotFound:
                throw new BotIntegrationException(
                    BotIntegrationErrorKind.BotNotificationNotFound,
                    "Уведомление не найдено.");

            case BotNotificationUpdateResult.Conflict:
                _logger?.LogWarning(
                    "Отклонён ACK для уведомления Bot Outbox (NotificationId={NotificationId}): запись не в обработке или передан неактуальный ClaimToken.",
                    notificationId);
                throw new BotIntegrationException(
                    BotIntegrationErrorKind.BotNotificationClaimConflict,
                    "Уведомление не находится в обработке с указанным токеном захвата.");

            default:
                throw new InvalidOperationException($"Неподдерживаемый результат обновления Outbox: {outcome}.");
        }
    }

    /// <summary>
    /// Фиксирует неудачную попытку доставки, рассчитывает задержку следующей попытки на сервере
    /// или переводит уведомление в статус <c>Failed</c> при исчерпании лимита попыток.
    /// </summary>
    /// <param name="notificationId">Идентификатор уведомления.</param>
    /// <param name="claimToken">Токен владения арендой.</param>
    /// <param name="error">Техническое описание ошибки (будет очищено от чувствительных данных).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    public async Task RetryAsync(
        int notificationId,
        Guid claimToken,
        string? error,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(notificationId);
        if (claimToken == Guid.Empty)
        {
            throw new ArgumentException("Токен захвата (ClaimToken) не может быть пустым.", nameof(claimToken));
        }

        var utcNow = _timeProvider.GetUtcNow().UtcDateTime;
        var sanitizedError = SanitizeError(error);

        var result = await _botNotificationRepository.RetryAsync(
            notificationId,
            claimToken,
            _options.NotificationMaxAttempts,
            attemptNumber => utcNow.Add(CalculateRetryDelay(attemptNumber)),
            sanitizedError,
            cancellationToken);

        switch (result.Outcome)
        {
            case BotNotificationUpdateResult.Updated:
                if (result.NewStatus == BotNotificationStatus.Failed)
                {
                    _logger?.LogWarning(
                        "Исчерпан лимит попыток доставки уведомления Bot Outbox (NotificationId={NotificationId}, UserId={UserId}, Attempts={Attempts}, Status={Status}).",
                        notificationId,
                        result.UserId,
                        result.Attempts,
                        result.NewStatus);
                }
                else
                {
                    _logger?.LogInformation(
                        "Запланирована повторная доставка уведомления Bot Outbox (NotificationId={NotificationId}, UserId={UserId}, Attempts={Attempts}, NextAttemptAt={NextAttemptAt}).",
                        notificationId,
                        result.UserId,
                        result.Attempts,
                        result.NextAttemptAt);
                }

                break;

            case BotNotificationUpdateResult.NotFound:
                throw new BotIntegrationException(
                    BotIntegrationErrorKind.BotNotificationNotFound,
                    "Уведомление не найдено.");

            case BotNotificationUpdateResult.Conflict:
                _logger?.LogWarning(
                    "Отклонён Retry для уведомления Bot Outbox (NotificationId={NotificationId}): текущий статус {Status} или неактуальный ClaimToken.",
                    notificationId,
                    result.NewStatus);
                throw new BotIntegrationException(
                    BotIntegrationErrorKind.BotNotificationClaimConflict,
                    "Уведомление не находится в обработке с указанным токеном захвата.");

            default:
                throw new InvalidOperationException($"Неподдерживаемый результат обновления Outbox: {result.Outcome}.");
        }
    }

    /// <summary>
    /// Вычисляет экспоненциальную задержку перед повторной попыткой доставки с ограничением максимума.
    /// </summary>
    /// <param name="attemptNumber">Номер выполненной неудачной попытки (начиная с 1).</param>
    /// <returns>Интервал ожидания перед следующей попыткой.</returns>
    public TimeSpan CalculateRetryDelay(int attemptNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(attemptNumber, 1);

        var multiplier = Math.Pow(2, attemptNumber - 1);
        var rawSeconds = _options.NotificationRetryBaseSeconds * multiplier;
        var boundedSeconds = Math.Min(rawSeconds, _options.NotificationRetryMaxSeconds);

        return TimeSpan.FromSeconds(boundedSeconds);
    }

    /// <summary>
    /// Санитизирует диагностическое сообщение об ошибке доставки, исключая секреты, токены, строки подключения и стек вызовов.
    /// </summary>
    /// <param name="rawError">Исходное сообщение об ошибке от Bot-клиента.</param>
    /// <returns>Безопасная усечённая строка или <c>null</c>, если входная строка пуста.</returns>
    public static string? SanitizeError(string? rawError)
    {
        if (string.IsNullOrWhiteSpace(rawError))
        {
            return null;
        }

        var message = StripStackTrace(rawError).Trim();
        if (string.IsNullOrWhiteSpace(message))
        {
            return null;
        }

        if (ContainsSensitiveData(message))
        {
            return RedactedSensitiveErrorMessage;
        }

        message = TelegramBotTokenRegex().Replace(message, "bot[REDACTED]");
        message = StartTokenQueryRegex().Replace(message, "$1[REDACTED]");
        message = WindowsPathWithFileRegex().Replace(message, "$1");
        message = WindowsPathRegex().Replace(message, "[путь]");
        message = UnixPathWithFileRegex().Replace(message, "$1");
        message = UnixPathRegex().Replace(message, "[путь]");
        message = UncPathRegex().Replace(message, "[путь]");

        message = message.Trim();
        if (message.Length > MaxErrorLength)
        {
            message = message[..MaxErrorLength];
        }

        return message;
    }

    private static Guid CreateCryptographicClaimToken()
    {
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes);

        // RFC 4122 v4 version & variant bits (122 бита криптостойкой энтропии CSPRNG).
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);

        return new Guid(bytes, bigEndian: true);
    }

    private static JsonElement ParsePayloadElement(string payloadJson)
    {
        using var document = JsonDocument.Parse(payloadJson);
        return document.RootElement.Clone();
    }

    private static string StripStackTrace(string message)
    {
        string[] markers = ["\n   at ", "\r\n   at ", "\n   в ", "\r\n   в "];
        var earliestIndex = -1;

        foreach (var marker in markers)
        {
            var index = message.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index >= 0 && (earliestIndex < 0 || index < earliestIndex))
            {
                earliestIndex = index;
            }
        }

        return earliestIndex >= 0 ? message[..earliestIndex].Trim() : message;
    }

    private static bool ContainsSensitiveData(string message)
    {
        string[] sensitivePatterns =
        [
            "ghp_",
            "github_pat_",
            "gho_",
            "ghu_",
            "ghs_",
            "ghr_",
            "connectionstring",
            "host=",
            "password=",
            "user id=",
            "username=",
            "x-netscope-bot-key",
            "authorization:",
            "bearer "
        ];

        foreach (var pattern in sensitivePatterns)
        {
            if (message.Contains(pattern, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"\bbot\d{5,}:[A-Za-z0-9_-]{20,}\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TelegramBotTokenRegex();

    [GeneratedRegex(@"([?&]start=)[^&\s]+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex StartTokenQueryRegex();

    [GeneratedRegex(@"[A-Za-z]:\\[^:\r\n\t()]+?\\([a-zA-Z0-9_.-]+\.[a-zA-Z0-9]+)", RegexOptions.CultureInvariant)]
    private static partial Regex WindowsPathWithFileRegex();

    [GeneratedRegex(@"[A-Za-z]:\\[^:\r\n\t()]+", RegexOptions.CultureInvariant)]
    private static partial Regex WindowsPathRegex();

    [GeneratedRegex(@"/(?:Users|home|var|tmp|etc|opt|usr|app|srv|root)/[^:\r\n\t()]+?/([a-zA-Z0-9_.-]+\.[a-zA-Z0-9]+)", RegexOptions.CultureInvariant)]
    private static partial Regex UnixPathWithFileRegex();

    [GeneratedRegex(@"/(?:Users|home|var|tmp|etc|opt|usr|app|srv|root)/[^:\r\n\t()]+", RegexOptions.CultureInvariant)]
    private static partial Regex UnixPathRegex();

    [GeneratedRegex(@"\\\\[^:\r\n\t()]+", RegexOptions.CultureInvariant)]
    private static partial Regex UncPathRegex();
}
