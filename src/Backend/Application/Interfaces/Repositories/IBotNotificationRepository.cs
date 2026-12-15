using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Application.Interfaces.Repositories;

/// <summary>
/// Запись захваченного уведомления из Outbox вместе с актуальными реквизитами получателя.
/// </summary>
/// <param name="Id">Идентификатор уведомления.</param>
/// <param name="UserId">Идентификатор пользователя NetScope.</param>
/// <param name="BotAccountId">Идентификатор привязанного Bot-аккаунта.</param>
/// <param name="BotUserId">Идентификатор пользователя во внешней платформе Bot.</param>
/// <param name="BotChatId">Идентификатор чата во внешней платформе Bot.</param>
/// <param name="NotificationType">Тип уведомления.</param>
/// <param name="Payload">Полезная нагрузка JSON.</param>
/// <param name="ClaimToken">Уникальный токен владения арендой.</param>
/// <param name="Attempts">Текущее число зарегистрированных неудачных попыток доставки.</param>
/// <param name="CreatedAt">Дата создания уведомления (UTC).</param>
/// <param name="LockedUntil">Срок окончания выданной аренды (UTC).</param>
public sealed record ClaimedBotNotificationRecord(
    int Id,
    int UserId,
    int BotAccountId,
    long BotUserId,
    long BotChatId,
    BotNotificationType NotificationType,
    string Payload,
    Guid ClaimToken,
    int Attempts,
    DateTime CreatedAt,
    DateTime LockedUntil);

/// <summary>
/// Результат атомарной операции подтверждения или возврата уведомления Outbox.
/// </summary>
public enum BotNotificationUpdateResult
{
    /// <summary>Операция успешно применена к захваченному уведомлению.</summary>
    Updated,

    /// <summary>Уведомление с указанным идентификатором не найдено.</summary>
    NotFound,

    /// <summary>Уведомление не находится в статусе Processing с указанным ClaimToken.</summary>
    Conflict
}

/// <summary>
/// Результат атомарной обработки запроса Retry для уведомления Outbox.
/// </summary>
/// <param name="Outcome">Исход обновления записи.</param>
/// <param name="NewStatus">Новый статус уведомления при успешном обновлении или актуальный статус при конфликте.</param>
/// <param name="Attempts">Итоговое значение счётчика попыток.</param>
/// <param name="NextAttemptAt">Время следующей попытки (UTC), если уведомление возвращено в очередь Pending.</param>
/// <param name="UserId">Идентификатор пользователя NetScope (если запись найдена).</param>
public sealed record BotNotificationRetryResult(
    BotNotificationUpdateResult Outcome,
    BotNotificationStatus? NewStatus,
    int Attempts,
    DateTime? NextAttemptAt,
    int? UserId = null);

/// <summary>
/// Репозиторий для работы с записями очереди исходящих уведомлений Bot.
/// </summary>
public interface IBotNotificationRepository
{
    /// <summary>Возвращает запись уведомления по её идентификатору.</summary>
    /// <param name="id">Идентификатор уведомления.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденное уведомление или <c>null</c>.</returns>
    Task<BotNotification?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Возвращает список уведомлений, относящихся к указанному пользователю.</summary>
    /// <param name="userId">Идентификатор пользователя NetScope.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список уведомлений пользователя.</returns>
    Task<IReadOnlyList<BotNotification>> GetByUserIdAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Возвращает ожидающие отправки уведомления, срок следующей попытки которых уже наступил.</summary>
    /// <param name="utcNow">Текущее время UTC.</param>
    /// <param name="maxCount">Максимальное количество возвращаемых записей.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список ожидающих уведомлений.</returns>
    Task<IReadOnlyList<BotNotification>> GetPendingAsync(DateTime utcNow, int maxCount, CancellationToken cancellationToken = default);

    /// <summary>Добавляет новое уведомление в очередь Outbox.</summary>
    /// <param name="notification">Сущность уведомления.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task AddAsync(BotNotification notification, CancellationToken cancellationToken = default);

    /// <summary>Сохраняет изменения существующей записи уведомления.</summary>
    /// <param name="notification">Сущность уведомления.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task UpdateAsync(BotNotification notification, CancellationToken cancellationToken = default);

    /// <summary>
    /// Переводит в статус <c>Cancelled</c> все ожидающие и захваченные уведомления (<c>Pending</c>, <c>Processing</c>)
    /// пользователя, связанные с отвязываемым Bot-аккаунтом, сбрасывая <c>ClaimToken</c> и <c>LockedUntil</c>.
    /// Терминальные записи (<c>Sent</c>, <c>Failed</c>, <c>Cancelled</c>) не изменяются.
    /// </summary>
    /// <param name="userId">Идентификатор пользователя NetScope.</param>
    /// <param name="botAccountId">Идентификатор отвязываемой привязки либо <c>null</c>.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Количество отменённых уведомлений.</returns>
    Task<int> CancelPendingAndProcessingByUserIdAsync(int userId, int? botAccountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Атомарно захватывает до <paramref name="batchSize"/> готовых уведомлений для активных привязок с включёнными уведомлениями,
    /// переводя их в статус <c>Processing</c> с назначением аренды и уникального <c>ClaimToken</c>.
    /// </summary>
    /// <param name="batchSize">Максимальный размер пакета.</param>
    /// <param name="maxAttempts">Максимальное допустимое число неудачных попыток.</param>
    /// <param name="leaseDuration">Длительность аренды.</param>
    /// <param name="utcNow">Текущее время UTC.</param>
    /// <param name="claimTokenFactory">Генератор уникального токена захвата.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список захваченных уведомлений с актуальными данными получателей.</returns>
    Task<IReadOnlyList<ClaimedBotNotificationRecord>> ClaimBatchAsync(
        int batchSize,
        int maxAttempts,
        TimeSpan leaseDuration,
        DateTime utcNow,
        Func<Guid> claimTokenFactory,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Атомарно подтверждает доставку уведомления по точному совпадению ID, статуса <c>Processing</c> и <paramref name="claimToken"/>.
    /// </summary>
    /// <param name="notificationId">Идентификатор уведомления.</param>
    /// <param name="claimToken">Токен владения арендой.</param>
    /// <param name="utcNow">Текущее время UTC (фиксируется в <c>SentAt</c>).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Исход операции подтверждения.</returns>
    Task<BotNotificationUpdateResult> AcknowledgeAsync(
        int notificationId,
        Guid claimToken,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Атомарно фиксирует неудачную попытку доставки по точному совпадению ID, статуса <c>Processing</c> и <paramref name="claimToken"/>:
    /// увеличивает счётчик попыток, сбрасывает аренду и переводит запись в <c>Pending</c> (с новым <c>NextAttemptAt</c>) либо в <c>Failed</c>.
    /// </summary>
    /// <param name="notificationId">Идентификатор уведомления.</param>
    /// <param name="claimToken">Токен владения арендой.</param>
    /// <param name="maxAttempts">Максимальное число попыток до перевода в <c>Failed</c>.</param>
    /// <param name="nextAttemptAtFactory">Функция расчёта времени следующей попытки на основе нового номера попытки.</param>
    /// <param name="lastError">Санитизированное описание ошибки.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Детальный результат операции повтора.</returns>
    Task<BotNotificationRetryResult> RetryAsync(
        int notificationId,
        Guid claimToken,
        int maxAttempts,
        Func<int, DateTime> nextAttemptAtFactory,
        string? lastError,
        CancellationToken cancellationToken = default);
}
