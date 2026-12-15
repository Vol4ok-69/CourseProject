using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Exceptions;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Domain.Entities;

namespace NetScope.Backend.Application.Services;

/// <summary>
/// Сервис управления учётными записями пользователей и их ролями.
/// </summary>
/// <param name="userRepository">Репозиторий пользователей.</param>
/// <param name="roleRepository">Репозиторий ролей.</param>
public class UserService(IUserRepository userRepository, IRoleRepository roleRepository)
{
    /// <summary>
    /// Возвращает постраничный список пользователей.
    /// </summary>
    /// <param name="page">Номер страницы.</param>
    /// <param name="pageSize">Размер страницы.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Кортеж из списка пользователей текущей страницы и их общего количества.</returns>
    public async Task<(IReadOnlyList<User> Items, int TotalCount)> GetAllAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        return await userRepository.GetAllAsync(page, pageSize, cancellationToken);
    }

    /// <summary>
    /// Возвращает пользователя по его идентификатору.
    /// </summary>
    /// <param name="id">Идентификатор пользователя.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденный пользователь или <c>null</c>.</returns>
    public async Task<User?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return await userRepository.GetByIdAsync(id, cancellationToken);
    }

    /// <summary>
    /// Обновляет данные профиля пользователя.
    /// </summary>
    /// <param name="id">Идентификатор пользователя.</param>
    /// <param name="dto">Новые данные пользователя.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Обновлённый пользователь или <c>null</c>, если пользователь не найден.</returns>
    public async Task<User?> UpdateAsync(int id, UpdateUserDto dto, CancellationToken cancellationToken = default)
    {
        var user = await userRepository.GetByIdAsync(id, cancellationToken);

        if (user is null)
        {
            return null;
        }

        var existingUser = await userRepository.GetByUsernameAsync(dto.Username, cancellationToken);

        if (existingUser is not null && existingUser.Id != user.Id)
        {
            throw new InvalidOperationException("Пользователь с таким именем уже существует.");
        }

        user.Username = dto.Username;

        await userRepository.UpdateAsync(user, cancellationToken);

        return await userRepository.GetByIdAsync(user.Id, cancellationToken);
    }

    /// <summary>
    /// Изменяет роль пользователя с проверкой защиты последнего администратора.
    /// </summary>
    /// <param name="id">Идентификатор пользователя.</param>
    /// <param name="dto">Целевой идентификатор роли.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Обновлённый пользователь или <c>null</c>, если пользователь не найден.</returns>
    public async Task<User?> UpdateRoleAsync(int id, UpdateUserRoleDto dto, CancellationToken cancellationToken = default)
    {
        var user = await userRepository.GetByIdAsync(id, cancellationToken);

        if (user is null)
        {
            return null;
        }

        var newRole = await roleRepository.GetByIdAsync(dto.RoleId, cancellationToken)
            ?? throw new InvalidOperationException("Роль не найдена.");

        if (user.RoleId == newRole.Id)
        {
            return user;
        }

        var isCurrentAdmin = string.Equals(user.Role?.Name, "Admin", StringComparison.OrdinalIgnoreCase);
        var isNewAdmin = string.Equals(newRole.Name, "Admin", StringComparison.OrdinalIgnoreCase);

        // Если пользователь не является администратором или роль повышается до Admin — защита не требуется
        if (!isCurrentAdmin || isNewAdmin)
        {
            user.RoleId = newRole.Id;
            await userRepository.UpdateAsync(user, cancellationToken);
            return await userRepository.GetByIdAsync(user.Id, cancellationToken);
        }

        // Понижение роли администратора: требуется транзакционная защита инварианта последнего администратора
        await using var transaction = await userRepository.BeginAdminProtectionTransactionAsync(cancellationToken);

        var currentUser = await userRepository.GetByIdAsync(id, cancellationToken);
        if (currentUser is null)
        {
            return null;
        }

        if (!string.Equals(currentUser.Role?.Name, "Admin", StringComparison.OrdinalIgnoreCase))
        {
            currentUser.RoleId = newRole.Id;
            await userRepository.UpdateAsync(currentUser, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return await userRepository.GetByIdAsync(currentUser.Id, cancellationToken);
        }

        var adminCount = await userRepository.CountAdminsAsync(cancellationToken);
        if (adminCount <= 1)
        {
            throw new LastAdminProtectionException("Невозможно удалить или понизить роль последнего администратора системы.");
        }

        currentUser.RoleId = newRole.Id;
        await userRepository.UpdateAsync(currentUser, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await userRepository.GetByIdAsync(currentUser.Id, cancellationToken);
    }

    /// <summary>
    /// Удаляет пользователя с проверкой отсутствия проектов и защиты последнего администратора.
    /// </summary>
    /// <param name="id">Идентификатор пользователя.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns><c>true</c>, если пользователь удалён; <c>false</c>, если пользователь не найден.</returns>
    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var user = await userRepository.GetByIdAsync(id, cancellationToken);

        if (user is null)
        {
            return false;
        }

        var isAdmin = string.Equals(user.Role?.Name, "Admin", StringComparison.OrdinalIgnoreCase);

        if (!isAdmin)
        {
            if (await userRepository.HasProjectsAsync(id, cancellationToken))
            {
                throw new InvalidOperationException("Нельзя удалить пользователя, у которого есть проекты.");
            }

            await userRepository.DeleteAsync(user, cancellationToken);
            return true;
        }

        // Удаление администратора: требуется транзакционная защита инварианта последнего администратора
        await using var transaction = await userRepository.BeginAdminProtectionTransactionAsync(cancellationToken);

        var currentUser = await userRepository.GetByIdAsync(id, cancellationToken);
        if (currentUser is null)
        {
            return false;
        }

        var isStillAdmin = string.Equals(currentUser.Role?.Name, "Admin", StringComparison.OrdinalIgnoreCase);
        if (isStillAdmin)
        {
            var adminCount = await userRepository.CountAdminsAsync(cancellationToken);
            if (adminCount <= 1)
            {
                throw new LastAdminProtectionException("Невозможно удалить или понизить роль последнего администратора системы.");
            }
        }

        if (await userRepository.HasProjectsAsync(id, cancellationToken))
        {
            throw new InvalidOperationException("Нельзя удалить пользователя, у которого есть проекты.");
        }

        await userRepository.DeleteAsync(currentUser, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return true;
    }
}
