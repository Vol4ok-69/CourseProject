using System.Text.RegularExpressions;

namespace NetScope.Backend.Application.Configuration;

/// <summary>
/// Параметры конфигурации интеграции Backend с внешним Bot-клиентом.
/// </summary>
public sealed partial class BotOptions
{
    /// <summary>Имя секции конфигурации.</summary>
    public const string SectionName = "Bot";

    /// <summary>Срок действия одноразового токена привязки по умолчанию (в минутах).</summary>
    public const int DefaultLinkTokenLifetimeMinutes = 5;

    /// <summary>Максимально допустимый срок действия токена привязки (в минутах).</summary>
    public const int MaxLinkTokenLifetimeMinutes = 1440;

    /// <summary>Максимальное число попыток доставки уведомления по умолчанию.</summary>
    public const int DefaultNotificationMaxAttempts = 5;

    /// <summary>Максимально допустимое настраиваемое число попыток доставки уведомления.</summary>
    public const int MaxAllowedNotificationMaxAttempts = 100;

    /// <summary>Длительность аренды (lease) уведомления в обработке по умолчанию (в секундах).</summary>
    public const int DefaultNotificationLeaseSeconds = 60;

    /// <summary>Максимально допустимая длительность аренды уведомления (в секундах).</summary>
    public const int MaxAllowedNotificationLeaseSeconds = 3600;

    /// <summary>Максимальный размер пакета при захвате уведомлений по умолчанию.</summary>
    public const int DefaultNotificationMaxBatchSize = 50;

    /// <summary>Максимально допустимый размер пакета при захвате уведомлений.</summary>
    public const int MaxAllowedNotificationMaxBatchSize = 200;

    /// <summary>Базовая задержка перед повторной доставкой уведомления по умолчанию (в секундах).</summary>
    public const int DefaultNotificationRetryBaseSeconds = 10;

    /// <summary>Максимально допустимая базовая задержка перед повторной доставкой (в секундах).</summary>
    public const int MaxAllowedNotificationRetryBaseSeconds = 3600;

    /// <summary>Максимальная задержка перед повторной доставкой уведомления по умолчанию (в секундах).</summary>
    public const int DefaultNotificationRetryMaxSeconds = 900;

    /// <summary>Максимально допустимый потолок задержки повторной доставки (в секундах).</summary>
    public const int MaxAllowedNotificationRetryMaxSeconds = 86400;

    /// <summary>
    /// Срок действия одноразового токена привязки в минутах.
    /// </summary>
    public int LinkTokenLifetimeMinutes { get; set; } = DefaultLinkTokenLifetimeMinutes;

    /// <summary>
    /// Публичное имя Bot в Telegram для формирования deep link (без символа <c>@</c>).
    /// Может быть не задано до развёртывания Bot-клиента.
    /// </summary>
    public string? Username { get; set; }

    /// <summary>
    /// Максимальное количество попыток доставки одного уведомления до перевода в статус <c>Failed</c>.
    /// </summary>
    public int NotificationMaxAttempts { get; set; } = DefaultNotificationMaxAttempts;

    /// <summary>
    /// Длительность аренды уведомления при захвате (в секундах).
    /// </summary>
    public int NotificationLeaseSeconds { get; set; } = DefaultNotificationLeaseSeconds;

    /// <summary>
    /// Максимальное количество уведомлений, выдаваемых за один запрос <c>claim</c>.
    /// </summary>
    public int NotificationMaxBatchSize { get; set; } = DefaultNotificationMaxBatchSize;

    /// <summary>
    /// Базовая задержка экспоненциального отката перед повторной попыткой (в секундах).
    /// </summary>
    public int NotificationRetryBaseSeconds { get; set; } = DefaultNotificationRetryBaseSeconds;

    /// <summary>
    /// Верхняя граница экспоненциальной задержки перед повторной попыткой (в секундах).
    /// </summary>
    public int NotificationRetryMaxSeconds { get; set; } = DefaultNotificationRetryMaxSeconds;

    /// <summary>
    /// Проверяет корректность и нормализует параметры конфигурации Bot.
    /// </summary>
    /// <param name="linkTokenLifetimeMinutes">Срок действия токена привязки в минутах либо <c>null</c> для значения по умолчанию.</param>
    /// <param name="username">Имя Bot во внешней платформе либо <c>null</c>.</param>
    /// <param name="notificationMaxAttempts">Максимальное число попыток доставки уведомления.</param>
    /// <param name="notificationLeaseSeconds">Длительность аренды уведомления в секундах.</param>
    /// <param name="notificationMaxBatchSize">Максимальный размер пакета при захвате уведомлений.</param>
    /// <param name="notificationRetryBaseSeconds">Базовая задержка повторной доставки в секундах.</param>
    /// <param name="notificationRetryMaxSeconds">Максимальная задержка повторной доставки в секундах.</param>
    /// <returns>Проверенный и нормализованный экземпляр <see cref="BotOptions"/>.</returns>
    public static BotOptions ValidateAndNormalize(
        int? linkTokenLifetimeMinutes,
        string? username,
        int? notificationMaxAttempts = null,
        int? notificationLeaseSeconds = null,
        int? notificationMaxBatchSize = null,
        int? notificationRetryBaseSeconds = null,
        int? notificationRetryMaxSeconds = null)
    {
        var resolvedLifetime = linkTokenLifetimeMinutes ?? DefaultLinkTokenLifetimeMinutes;
        if (resolvedLifetime is < 1 or > MaxLinkTokenLifetimeMinutes)
        {
            throw new InvalidOperationException(
                $"Параметр конфигурации 'Bot:LinkTokenLifetimeMinutes' должен находиться в диапазоне от 1 до {MaxLinkTokenLifetimeMinutes}. " +
                $"Фактическое значение: {resolvedLifetime}.");
        }

        var resolvedMaxAttempts = notificationMaxAttempts ?? DefaultNotificationMaxAttempts;
        if (resolvedMaxAttempts is < 1 or > MaxAllowedNotificationMaxAttempts)
        {
            throw new InvalidOperationException(
                $"Параметр конфигурации 'Bot:NotificationMaxAttempts' должен находиться в диапазоне от 1 до {MaxAllowedNotificationMaxAttempts}. " +
                $"Фактическое значение: {resolvedMaxAttempts}.");
        }

        var resolvedLeaseSeconds = notificationLeaseSeconds ?? DefaultNotificationLeaseSeconds;
        if (resolvedLeaseSeconds is < 1 or > MaxAllowedNotificationLeaseSeconds)
        {
            throw new InvalidOperationException(
                $"Параметр конфигурации 'Bot:NotificationLeaseSeconds' должен находиться в диапазоне от 1 до {MaxAllowedNotificationLeaseSeconds}. " +
                $"Фактическое значение: {resolvedLeaseSeconds}.");
        }

        var resolvedMaxBatchSize = notificationMaxBatchSize ?? DefaultNotificationMaxBatchSize;
        if (resolvedMaxBatchSize is < 1 or > MaxAllowedNotificationMaxBatchSize)
        {
            throw new InvalidOperationException(
                $"Параметр конфигурации 'Bot:NotificationMaxBatchSize' должен находиться в диапазоне от 1 до {MaxAllowedNotificationMaxBatchSize}. " +
                $"Фактическое значение: {resolvedMaxBatchSize}.");
        }

        var resolvedRetryBaseSeconds = notificationRetryBaseSeconds ?? DefaultNotificationRetryBaseSeconds;
        if (resolvedRetryBaseSeconds is < 1 or > MaxAllowedNotificationRetryBaseSeconds)
        {
            throw new InvalidOperationException(
                $"Параметр конфигурации 'Bot:NotificationRetryBaseSeconds' должен находиться в диапазоне от 1 до {MaxAllowedNotificationRetryBaseSeconds}. " +
                $"Фактическое значение: {resolvedRetryBaseSeconds}.");
        }

        var resolvedRetryMaxSeconds = notificationRetryMaxSeconds ?? DefaultNotificationRetryMaxSeconds;
        if (resolvedRetryMaxSeconds < resolvedRetryBaseSeconds || resolvedRetryMaxSeconds > MaxAllowedNotificationRetryMaxSeconds)
        {
            throw new InvalidOperationException(
                $"Параметр конфигурации 'Bot:NotificationRetryMaxSeconds' должен находиться в диапазоне от {resolvedRetryBaseSeconds} до {MaxAllowedNotificationRetryMaxSeconds}. " +
                $"Фактическое значение: {resolvedRetryMaxSeconds}.");
        }

        string? normalizedUsername = null;
        if (!string.IsNullOrWhiteSpace(username))
        {
            var candidate = username.Trim();
            if (candidate.StartsWith('@'))
            {
                candidate = candidate[1..];
            }

            if (!BotUsernameRegex().IsMatch(candidate))
            {
                throw new InvalidOperationException(
                    "Параметр конфигурации 'Bot:Username' содержит недопустимые символы. " +
                    "Допускаются только латинские буквы, цифры и символ '_' (длина от 3 до 64 символов).");
            }

            normalizedUsername = candidate;
        }

        return new BotOptions
        {
            LinkTokenLifetimeMinutes = resolvedLifetime,
            Username = normalizedUsername,
            NotificationMaxAttempts = resolvedMaxAttempts,
            NotificationLeaseSeconds = resolvedLeaseSeconds,
            NotificationMaxBatchSize = resolvedMaxBatchSize,
            NotificationRetryBaseSeconds = resolvedRetryBaseSeconds,
            NotificationRetryMaxSeconds = resolvedRetryMaxSeconds
        };
    }

    [GeneratedRegex("^[A-Za-z0-9_]{3,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex BotUsernameRegex();
}
