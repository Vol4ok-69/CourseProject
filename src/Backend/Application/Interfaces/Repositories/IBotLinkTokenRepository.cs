using NetScope.Backend.Domain.Entities;

namespace NetScope.Backend.Application.Interfaces.Repositories;

/// <summary>
/// Репозиторий для работы с одноразовыми токенами привязки Bot-аккаунта.
/// </summary>
public interface IBotLinkTokenRepository
{
    /// <summary>Возвращает токен привязки по его идентификатору.</summary>
    /// <param name="id">Идентификатор токена привязки.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденный токен или <c>null</c>.</returns>
    Task<BotLinkToken?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Возвращает токен привязки по хешу токена.</summary>
    /// <param name="tokenHash">Криптографический хеш токена.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденный токен или <c>null</c>.</returns>
    Task<BotLinkToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает токен привязки по хешу токена с блокировкой строки на время текущей транзакции (FOR UPDATE в PostgreSQL).
    /// </summary>
    /// <param name="tokenHash">Криптографический хеш токена.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденный токен или <c>null</c>.</returns>
    Task<BotLinkToken?> GetByTokenHashForUpdateAsync(string tokenHash, CancellationToken cancellationToken = default);

    /// <summary>Возвращает неиспользованные, неотозванные и непросроченные токены привязки пользователя.</summary>
    /// <param name="userId">Идентификатор пользователя NetScope.</param>
    /// <param name="utcNow">Текущее время UTC для проверки срока действия.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список активных токенов пользователя.</returns>
    Task<IReadOnlyList<BotLinkToken>> GetActiveByUserIdAsync(int userId, DateTime utcNow, CancellationToken cancellationToken = default);

    /// <summary>Добавляет новый токен привязки в репозиторий.</summary>
    /// <param name="token">Сущность токена привязки.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task AddAsync(BotLinkToken token, CancellationToken cancellationToken = default);

    /// <summary>Сохраняет изменения существующего токена привязки.</summary>
    /// <param name="token">Сущность токена привязки.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task UpdateAsync(BotLinkToken token, CancellationToken cancellationToken = default);

    /// <summary>
    /// Отзывает все неиспользованные и ещё не отозванные токены привязки указанного пользователя.
    /// </summary>
    /// <param name="userId">Идентификатор пользователя NetScope.</param>
    /// <param name="revokedAt">Время отзыва в формате UTC.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Количество отозванных токенов.</returns>
    Task<int> RevokeActiveByUserIdAsync(int userId, DateTime revokedAt, CancellationToken cancellationToken = default);
}
