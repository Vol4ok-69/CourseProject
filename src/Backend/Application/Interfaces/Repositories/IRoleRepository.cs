using NetScope.Backend.Domain.Entities;

namespace NetScope.Backend.Application.Interfaces.Repositories;

/// <summary>
/// Репозиторий для чтения справочника ролей пользователей.
/// </summary>
public interface IRoleRepository
{
    /// <summary>
    /// Возвращает роль по её уникальному идентификатору.
    /// </summary>
    /// <param name="id">Идентификатор роли.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденная роль или <c>null</c>, если роль не существует.</returns>
    Task<Role?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
}
