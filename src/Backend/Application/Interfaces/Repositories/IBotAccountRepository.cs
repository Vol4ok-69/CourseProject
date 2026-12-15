using NetScope.Backend.Domain.Entities;

namespace NetScope.Backend.Application.Interfaces.Repositories;

/// <summary>
/// Репозиторий для управления привязками пользователей NetScope к аккаунтам Bot-клиента.
/// </summary>
public interface IBotAccountRepository
{
    /// <summary>Возвращает привязку Bot-аккаунта по её идентификатору.</summary>
    /// <param name="id">Идентификатор привязки.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденная привязка или <c>null</c>.</returns>
    Task<BotAccount?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Возвращает привязку Bot-аккаунта для указанного пользователя NetScope.</summary>
    /// <param name="userId">Идентификатор пользователя NetScope.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденная привязка или <c>null</c>.</returns>
    Task<BotAccount?> GetByUserIdAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Возвращает привязку Bot-аккаунта по внешнему идентификатору пользователя Bot.</summary>
    /// <param name="botUserId">Идентификатор пользователя во внешней платформе Bot.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденная привязка или <c>null</c>.</returns>
    Task<BotAccount?> GetByBotUserIdAsync(long botUserId, CancellationToken cancellationToken = default);

    /// <summary>Добавляет новую привязку Bot-аккаунта в репозиторий.</summary>
    /// <param name="botAccount">Сущность привязки Bot-аккаунта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task AddAsync(BotAccount botAccount, CancellationToken cancellationToken = default);

    /// <summary>Сохраняет изменения существующей привязки Bot-аккаунта.</summary>
    /// <param name="botAccount">Сущность привязки Bot-аккаунта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task UpdateAsync(BotAccount botAccount, CancellationToken cancellationToken = default);

    /// <summary>Удаляет привязку Bot-аккаунта из репозитория.</summary>
    /// <param name="botAccount">Сущность привязки Bot-аккаунта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task DeleteAsync(BotAccount botAccount, CancellationToken cancellationToken = default);

    /// <summary>
    /// Открывает транзакцию с блокировкой операций интеграции Bot для указанного пользователя NetScope.
    /// </summary>
    /// <param name="userId">Идентификатор пользователя NetScope.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Объект транзакции интеграции Bot.</returns>
    Task<IBotIntegrationTransaction> BeginUserSyncTransactionAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Открывает транзакцию с упорядоченной блокировкой пользователя NetScope и внешнего идентификатора Bot
    /// для конкурентобезопасного погашения токена привязки.
    /// </summary>
    /// <param name="userId">Идентификатор пользователя NetScope.</param>
    /// <param name="botUserId">Внешний идентификатор пользователя Bot.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Объект транзакции интеграции Bot.</returns>
    Task<IBotIntegrationTransaction> BeginLinkRedemptionTransactionAsync(int userId, long botUserId, CancellationToken cancellationToken = default);
}
