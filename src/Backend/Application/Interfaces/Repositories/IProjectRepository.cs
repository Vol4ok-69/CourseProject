using Domain.Entities;

public interface IProjectRepository
{
    Task<Project?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Project>> FindByExactNameAsync(string name, int? ownerId = null, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Project>> FindByNormalizedRepoUrlAsync(string normalizedRepoUrl, int? ownerId = null, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Project>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Project>> GetByOwnerIdAsync(int ownerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает количество проектов, принадлежащих указанному пользователю.
    /// </summary>
    Task<int> CountByOwnerIdAsync(int ownerId, CancellationToken cancellationToken = default);

    Task AddAsync(Project project, CancellationToken cancellationToken = default);

    Task UpdateAsync(Project project, CancellationToken cancellationToken = default);

    Task DeleteAsync(Project project, CancellationToken cancellationToken = default);
}
