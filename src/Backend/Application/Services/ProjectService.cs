using System.Globalization;
using Application.Common;
using Application.DTOs;
using Application.Interfaces.Repositories;
using Domain.Entities;

namespace Application.Services;

public class ProjectService(IProjectRepository projectRepository)
{
    public async Task<Project?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return await projectRepository.GetByIdAsync(id, cancellationToken);
    }

    public async Task<IReadOnlyList<Project>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await projectRepository.GetAllAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Project>> GetByOwnerIdAsync(int ownerId, CancellationToken cancellationToken = default)
    {
        return await projectRepository.GetByOwnerIdAsync(ownerId, cancellationToken);
    }

    public async Task<int> CountByOwnerIdAsync(int ownerId, CancellationToken cancellationToken = default)
    {
        return await projectRepository.CountByOwnerIdAsync(ownerId, cancellationToken);
    }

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
