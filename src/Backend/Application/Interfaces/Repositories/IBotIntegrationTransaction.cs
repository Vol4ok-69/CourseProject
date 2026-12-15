namespace NetScope.Backend.Application.Interfaces.Repositories;

/// <summary>
/// Представляет транзакционную область блокировки для конкурентобезопасных операций привязки и отвязки Bot-аккаунтов.
/// </summary>
public interface IBotIntegrationTransaction : IAsyncDisposable
{
    /// <summary>
    /// Фиксирует транзакцию изменений интеграции Bot.
    /// </summary>
    Task CommitAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Откатывает транзакцию изменений интеграции Bot.
    /// </summary>
    Task RollbackAsync(CancellationToken cancellationToken = default);
}
