using NetScope.Backend.Domain.Entities;

namespace NetScope.Backend.Application.Interfaces.Repositories;

/// <summary>
/// Репозиторий для управления проектами.
/// </summary>
public interface IProjectRepository
{
    /// <summary>Возвращает проект по его уникальному идентификатору.</summary>
    /// <param name="id">Идентификатор проекта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденный проект или <c>null</c>.</returns>
    Task<Project?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Выполняет поиск проектов по точному имени, опционально ограничивая выборку владельцем.</summary>
    /// <param name="name">Точное имя проекта.</param>
    /// <param name="ownerId">Идентификатор владельца для фильтрации (опционально).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список найденных проектов.</returns>
    Task<IReadOnlyList<Project>> FindByExactNameAsync(string name, int? ownerId = null, CancellationToken cancellationToken = default);

    /// <summary>Выполняет поиск проектов по нормализованному URL репозитория.</summary>
    /// <param name="normalizedRepoUrl">Нормализованный URL репозитория.</param>
    /// <param name="ownerId">Идентификатор владельца для фильтрации (опционально).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список найденных проектов.</returns>
    Task<IReadOnlyList<Project>> FindByNormalizedRepoUrlAsync(string normalizedRepoUrl, int? ownerId = null, CancellationToken cancellationToken = default);

    /// <summary>Возвращает страницу проектов в системе.</summary>
    /// <param name="page">Номер страницы (начиная с 1).</param>
    /// <param name="pageSize">Размер страницы.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список проектов и общее количество записей.</returns>
    Task<(IReadOnlyList<Project> Items, int TotalCount)> GetAllAsync(int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>Возвращает список проектов, принадлежащих указанному владельцу.</summary>
    /// <param name="ownerId">Идентификатор владельца.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список проектов владельца.</returns>
    Task<IReadOnlyList<Project>> GetByOwnerIdAsync(int ownerId, CancellationToken cancellationToken = default);

    /// <summary>Возвращает страницу проектов, принадлежащих указанному владельцу.</summary>
    /// <param name="ownerId">Идентификатор владельца.</param>
    /// <param name="page">Номер страницы (начиная с 1).</param>
    /// <param name="pageSize">Размер страницы.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список проектов владельца и общее количество записей.</returns>
    Task<(IReadOnlyList<Project> Items, int TotalCount)> GetByOwnerIdAsync(int ownerId, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает количество проектов, принадлежащих указанному пользователю.
    /// </summary>
    Task<int> CountByOwnerIdAsync(int ownerId, CancellationToken cancellationToken = default);

    /// <summary>Добавляет новый проект в репозиторий.</summary>
    /// <param name="project">Сущность проекта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task AddAsync(Project project, CancellationToken cancellationToken = default);

    /// <summary>Сохраняет изменения существующего проекта.</summary>
    /// <param name="project">Сущность проекта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task UpdateAsync(Project project, CancellationToken cancellationToken = default);

    /// <summary>Удаляет проект из репозитория.</summary>
    /// <param name="project">Сущность проекта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task DeleteAsync(Project project, CancellationToken cancellationToken = default);
}
