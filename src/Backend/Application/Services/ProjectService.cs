using System.Globalization;
using NetScope.Backend.Application.Common;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Domain.Entities;

namespace NetScope.Backend.Application.Services;

/// <summary>
/// Сервис управления проектами и разрешения строковых селекторов проектов с проверкой прав доступа.
/// </summary>
/// <param name="projectRepository">Репозиторий проектов.</param>
public class ProjectService(IProjectRepository projectRepository)
{
    /// <summary>Возвращает проект по его идентификатору.</summary>
    /// <param name="id">Идентификатор проекта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденный проект или <c>null</c>.</returns>
    public async Task<Project?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return await projectRepository.GetByIdAsync(id, cancellationToken);
    }

    /// <summary>Возвращает постраничный список всех проектов.</summary>
    /// <param name="page">Номер страницы (начиная с 1).</param>
    /// <param name="pageSize">Размер страницы.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Кортеж из списка проектов текущей страницы и их общего количества.</returns>
    public async Task<(IReadOnlyList<Project> Items, int TotalCount)> GetAllAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        return await projectRepository.GetAllAsync(page, pageSize, cancellationToken);
    }

    /// <summary>Возвращает постраничный список проектов указанного владельца.</summary>
    /// <param name="ownerId">Идентификатор владельца.</param>
    /// <param name="page">Номер страницы (начиная с 1).</param>
    /// <param name="pageSize">Размер страницы.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Кортеж из списка проектов текущей страницы и их общего количества.</returns>
    public async Task<(IReadOnlyList<Project> Items, int TotalCount)> GetByOwnerIdAsync(
        int ownerId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        return await projectRepository.GetByOwnerIdAsync(ownerId, page, pageSize, cancellationToken);
    }

    /// <summary>Возвращает количество проектов указанного владельца.</summary>
    /// <param name="ownerId">Идентификатор владельца.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Число проектов владельца.</returns>
    public async Task<int> CountByOwnerIdAsync(int ownerId, CancellationToken cancellationToken = default)
    {
        return await projectRepository.CountByOwnerIdAsync(ownerId, cancellationToken);
    }

    /// <summary>Создаёт новый проект для указанного владельца.</summary>
    /// <param name="dto">Данные создаваемого проекта.</param>
    /// <param name="ownerId">Идентификатор владельца проекта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Созданная сущность проекта.</returns>
    public async Task<Project> CreateAsync(CreateProjectDto dto, int ownerId, CancellationToken cancellationToken = default)
    {
        var existingProjects = await projectRepository.GetByOwnerIdAsync(ownerId, cancellationToken);

        if (existingProjects.Any(project => string.Equals(project.Name, dto.Name, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Проект с таким именем уже существует.");
        }

        var project = new Project
        {
            Name = dto.Name,
            RepoUrl = dto.RepoUrl,
            OwnerId = ownerId
        };

        await projectRepository.AddAsync(project, cancellationToken);

        return project;
    }

    /// <summary>Обновляет параметры существующего проекта.</summary>
    /// <param name="id">Идентификатор проекта.</param>
    /// <param name="dto">Новые данные проекта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Обновлённый проект или <c>null</c>, если проект не найден.</returns>
    public async Task<Project?> UpdateAsync(int id, UpdateProjectDto dto, CancellationToken cancellationToken = default)
    {
        var project = await projectRepository.GetByIdAsync(id, cancellationToken);

        if (project is null)
        {
            return null;
        }

        var existingProjects = await projectRepository.GetByOwnerIdAsync(project.OwnerId, cancellationToken);

        if (existingProjects.Any(p => p.Id != id && string.Equals(p.Name, dto.Name, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("Проект с таким именем уже существует.");
        }

        project.Name = dto.Name;
        project.RepoUrl = dto.RepoUrl;

        await projectRepository.UpdateAsync(project, cancellationToken);

        return project;
    }

    /// <summary>Удаляет проект по его идентификатору.</summary>
    /// <param name="id">Идентификатор проекта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns><c>true</c>, если проект удалён; <c>false</c>, если проект не найден.</returns>
    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var project = await projectRepository.GetByIdAsync(id, cancellationToken);

        if (project is null)
        {
            return false;
        }

        await projectRepository.DeleteAsync(project, cancellationToken);

        return true;
    }

    /// <summary>
    /// Разрешает строковый селектор проекта (числовой ID, имя, URL или <c>sel_</c>) с проверкой прав доступа пользователя.
    /// </summary>
    /// <param name="projectSelector">Строковый селектор проекта.</param>
    /// <param name="currentUserId">Идентификатор текущего пользователя.</param>
    /// <param name="isAdmin">Признак наличия роли администратора у текущего пользователя.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Результат разрешения селектора с найденным проектом либо описанием ошибки доступа/поиска.</returns>
    public async Task<SelectorResolutionResult<Project>> ResolveProjectAsync(
        string projectSelector,
        int currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectSelector))
        {
            return SelectorResolutionResult<Project>.Failure(
                400,
                "Ошибка валидации",
                "Селектор проекта не может быть пустым.",
                "VALIDATION_FAILED");
        }

        var trimmed = projectSelector.Trim();

        if (trimmed.StartsWith(SelectorHelper.SelPrefix, StringComparison.Ordinal))
        {
            if (!SelectorHelper.TryDecodeSelSelector(trimmed, out var decodedValue, out var decodeError))
            {
                return SelectorResolutionResult<Project>.Failure(
                    400,
                    "Ошибка валидации",
                    decodeError ?? "Некорректный Base64Url-селектор значения.",
                    "VALIDATION_FAILED");
            }

            // Декодированное значение — исходный селектор; повторная обработка url_-формата не выполняется.
            return await ResolvePlainProjectAsync(decodedValue, currentUserId, isAdmin, cancellationToken);
        }

        if (trimmed.StartsWith(SelectorHelper.UrlPrefix, StringComparison.Ordinal))
        {
            if (!SelectorHelper.TryDecodeUrlSelector(trimmed, out var decodedUrl, out var decodeError))
            {
                return SelectorResolutionResult<Project>.Failure(
                    400,
                    "Ошибка валидации",
                    decodeError ?? "Некорректный Base64Url-селектор URL.",
                    "VALIDATION_FAILED");
            }

            if (!SelectorHelper.TryNormalizeGitHubRepoUrl(decodedUrl, out var normalizedUrl))
            {
                return SelectorResolutionResult<Project>.Failure(
                    400,
                    "Ошибка валидации",
                    "Некорректный URL репозитория GitHub.",
                    "INVALID_REPO_URL");
            }

            var scopedOwnerId = isAdmin ? (int?)null : currentUserId;
            var byUrl = await projectRepository.FindByNormalizedRepoUrlAsync(normalizedUrl, scopedOwnerId, cancellationToken);
            return ValidateProjectMatch(byUrl, currentUserId, isAdmin);
        }

        return await ResolvePlainProjectAsync(trimmed, currentUserId, isAdmin, cancellationToken);
    }

    private async Task<SelectorResolutionResult<Project>> ResolvePlainProjectAsync(
        string value,
        int currentUserId,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0)
        {
            var byId = await projectRepository.GetByIdAsync(id, cancellationToken);
            if (byId is null)
            {
                return SelectorResolutionResult<Project>.Failure(
                    404,
                    "Ресурс не найден",
                    "Проект не найден.",
                    "PROJECT_NOT_FOUND");
            }

            return AuthorizeProject(byId, currentUserId, isAdmin);
        }

        var ownerScope = isAdmin ? (int?)null : currentUserId;
        var byName = await projectRepository.FindByExactNameAsync(value, ownerScope, cancellationToken);
        if (byName.Count > 0)
        {
            return ValidateProjectMatch(byName, currentUserId, isAdmin);
        }

        if (SelectorHelper.TryNormalizeGitHubRepoUrl(value, out var directNormalizedUrl))
        {
            var byDirectUrl = await projectRepository.FindByNormalizedRepoUrlAsync(directNormalizedUrl, ownerScope, cancellationToken);
            return ValidateProjectMatch(byDirectUrl, currentUserId, isAdmin);
        }

        return SelectorResolutionResult<Project>.Failure(
            404,
            "Ресурс не найден",
            "Проект не найден.",
            "PROJECT_NOT_FOUND");
    }

    private static SelectorResolutionResult<Project> ValidateProjectMatch(
        IReadOnlyList<Project> matches,
        int currentUserId,
        bool isAdmin)
    {
        if (matches.Count == 0)
        {
            return SelectorResolutionResult<Project>.Failure(
                404,
                "Ресурс не найден",
                "Проект не найден.",
                "PROJECT_NOT_FOUND");
        }

        if (matches.Count > 1)
        {
            return SelectorResolutionResult<Project>.Failure(
                409,
                "Конфликт данных",
                "Указанный селектор проекта соответствует нескольким проектам.",
                "PROJECT_SELECTOR_AMBIGUOUS");
        }

        return AuthorizeProject(matches[0], currentUserId, isAdmin);
    }

    private static SelectorResolutionResult<Project> AuthorizeProject(
        Project project,
        int currentUserId,
        bool isAdmin)
    {
        if (!isAdmin && project.OwnerId != currentUserId)
        {
            return SelectorResolutionResult<Project>.Failure(
                403,
                "Доступ запрещён",
                "Доступ к проекту запрещён.",
                "FORBIDDEN");
        }

        return SelectorResolutionResult<Project>.Success(project);
    }
}
