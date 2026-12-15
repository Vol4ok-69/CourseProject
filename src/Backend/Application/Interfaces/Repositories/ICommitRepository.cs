using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Domain.Entities;

namespace NetScope.Backend.Application.Interfaces.Repositories;

/// <summary>
/// Репозиторий для управления коммитами проектов и пакетного сохранения результатов синхронизации с GitHub.
/// </summary>
public interface ICommitRepository
{
    /// <summary>Возвращает коммит по его уникальному идентификатору.</summary>
    /// <param name="id">Идентификатор коммита.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденный коммит или <c>null</c>.</returns>
    Task<Commit?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Возвращает коммит по его идентификатору с проверкой принадлежности указанному проекту.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="id">Идентификатор коммита.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденный коммит или <c>null</c>, если коммит не принадлежит проекту.</returns>
    Task<Commit?> GetByIdForProjectAsync(int projectId, int id, CancellationToken cancellationToken = default);

    /// <summary>Возвращает коммит проекта по точному хэшу.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="commitHash">Хэш (SHA) коммита.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденный коммит или <c>null</c>.</returns>
    Task<Commit?> GetByHashAsync(int projectId, string commitHash, CancellationToken cancellationToken = default);

    /// <summary>Возвращает последний коммит указанного проекта.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Последний коммит проекта или <c>null</c>, если коммитов нет.</returns>
    Task<Commit?> GetLatestByProjectIdAsync(int projectId, CancellationToken cancellationToken = default);

    /// <summary>Выполняет поиск коммитов проекта по префиксу хэша.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="hashPrefix">Префикс хэша коммита.</param>
    /// <param name="maxResults">Максимальное количество возвращаемых совпадений.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список найденных коммитов.</returns>
    Task<IReadOnlyList<Commit>> FindByHashPrefixAsync(int projectId, string hashPrefix, int maxResults = 2, CancellationToken cancellationToken = default);

    /// <summary>Выполняет поиск коммитов проекта по точному совпадению сообщения коммита.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="message">Текст сообщения коммита.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список найденных коммитов.</returns>
    Task<IReadOnlyList<Commit>> FindByExactMessageAsync(int projectId, string message, CancellationToken cancellationToken = default);

    /// <summary>Выполняет поиск коммитов проекта по нормализованному URL коммита на GitHub.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="normalizedGitHubUrl">Нормализованный URL коммита на GitHub.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список найденных коммитов.</returns>
    Task<IReadOnlyList<Commit>> FindByGitHubUrlAsync(int projectId, string normalizedGitHubUrl, CancellationToken cancellationToken = default);

    /// <summary>Возвращает постраничный список коммитов указанного проекта.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="page">Номер страницы.</param>
    /// <param name="pageSize">Размер страницы.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Кортеж из списка коммитов текущей страницы и общего количества коммитов проекта.</returns>
    Task<(IReadOnlyList<Commit> Items, int TotalCount)> GetByProjectIdAsync(int projectId, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>Добавляет новый коммит в репозиторий.</summary>
    /// <param name="commit">Сущность коммита.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task AddAsync(Commit commit, CancellationToken cancellationToken = default);

    /// <summary>Возвращает множество хэшей из переданной коллекции, уже существующих в проекте.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="commitHashes">Коллекция проверяемых хэшей.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Множество уже существующих хэшей.</returns>
    Task<IReadOnlySet<string>> GetExistingHashesAsync(int projectId, IReadOnlyCollection<string> commitHashes, CancellationToken cancellationToken = default);

    /// <summary>Возвращает словарь статуса верификации (существования на GitHub) для указанных хэшей коммитов.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="commitHashes">Коллекция проверяемых хэшей.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Словарь, сопоставляющий хэш коммита и признак его верификации.</returns>
    Task<IReadOnlyDictionary<string, bool>> GetHashesVerificationStatusAsync(int projectId, IReadOnlyCollection<string> commitHashes, CancellationToken cancellationToken = default);

    /// <summary>
    /// Атомарно сохраняет пакет новых и обновляемых коммитов вместе с новой контрольной точкой синхронизации проекта.
    /// </summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="newCommits">Список новых коммитов для добавления.</param>
    /// <param name="existingToUpdate">Список обновлений для существующих коммитов.</param>
    /// <param name="checkpoint">Новая контрольная точка синхронизации.</param>
    /// <param name="expectedCheckpoint">Ожидаемое текущее состояние контрольной точки для оптимистичной блокировки.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Результат пакетного сохранения синхронизации.</returns>
    Task<SyncBatchResult> SaveSyncBatchAsync(
        int projectId,
        IReadOnlyList<Commit> newCommits,
        IReadOnlyList<CommitUpdateDto> existingToUpdate,
        ProjectCheckpointDto checkpoint,
        ProjectCheckpointSnapshotDto expectedCheckpoint,
        CancellationToken cancellationToken = default);

    /// <summary>Пакетно добавляет список новых коммитов в репозиторий.</summary>
    /// <param name="commits">Список коммитов для добавления.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Количество фактически добавленных записей.</returns>
    Task<int> AddRangeAsync(IReadOnlyList<Commit> commits, CancellationToken cancellationToken = default);
}
