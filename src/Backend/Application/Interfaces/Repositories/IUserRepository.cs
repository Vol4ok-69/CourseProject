using NetScope.Backend.Domain.Entities;

namespace NetScope.Backend.Application.Interfaces.Repositories;

/// <summary>
/// Репозиторий для управления учётными записями пользователей.
/// </summary>
public interface IUserRepository
{
    /// <summary>Возвращает пользователя по его идентификатору.</summary>
    /// <param name="id">Идентификатор пользователя.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденный пользователь или <c>null</c>.</returns>
    Task<User?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Возвращает пользователя по его имени (логину).</summary>
    /// <param name="username">Имя пользователя.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденный пользователь или <c>null</c>.</returns>
    Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default);

    /// <summary>Возвращает постраничный список всех пользователей системы.</summary>
    /// <param name="page">Номер страницы.</param>
    /// <param name="pageSize">Размер страницы.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Кортеж из списка пользователей текущей страницы и их общего количества.</returns>
    Task<(IReadOnlyList<User> Items, int TotalCount)> GetAllAsync(int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>Добавляет нового пользователя в репозиторий.</summary>
    /// <param name="user">Сущность пользователя.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task AddAsync(User user, CancellationToken cancellationToken = default);

    /// <summary>Сохраняет изменения существующего пользователя.</summary>
    /// <param name="user">Сущность пользователя.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task UpdateAsync(User user, CancellationToken cancellationToken = default);

    /// <summary>Удаляет пользователя из репозитория.</summary>
    /// <param name="user">Сущность пользователя.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task DeleteAsync(User user, CancellationToken cancellationToken = default);

    /// <summary>Проверяет, существуют ли проекты, принадлежащие указанному пользователю.</summary>
    /// <param name="userId">Идентификатор пользователя.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns><c>true</c>, если у пользователя есть хотя бы один проект; иначе <c>false</c>.</returns>
    Task<bool> HasProjectsAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Возвращает количество пользователей с ролью администратора.</summary>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Число администраторов в системе.</returns>
    Task<int> CountAdminsAsync(CancellationToken cancellationToken = default);

    /// <summary>Открывает транзакцию с защитой от конкурентного удаления или понижения последнего администратора.</summary>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Объект транзакции репозитория пользователей.</returns>
    Task<IUserRepositoryTransaction> BeginAdminProtectionTransactionAsync(CancellationToken cancellationToken = default);
}
