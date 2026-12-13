using Domain.Entities;

namespace Application.Interfaces.Repositories;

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
}
