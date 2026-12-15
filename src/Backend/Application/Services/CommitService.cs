using System.Globalization;
using NetScope.Backend.Application.Common;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Exceptions;
using NetScope.Backend.Application.Interfaces;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Domain.Entities;

namespace NetScope.Backend.Application.Services;

/// <summary>
/// Сервис управления коммитами проектов и разрешения строковых селекторов коммитов.
/// </summary>
/// <param name="commitRepository">Репозиторий коммитов.</param>
/// <param name="projectRepository">Репозиторий проектов.</param>
/// <param name="gitHubService">Сервис взаимодействия с GitHub API.</param>
/// <param name="gitHubCredentialService">Сервис получения учётных данных GitHub для владельца проекта.</param>
public class CommitService(
    ICommitRepository commitRepository,
    IProjectRepository projectRepository,
    IGitHubService? gitHubService = null,
    IGitHubCredentialService? gitHubCredentialService = null)
{
    /// <summary>Возвращает коммит по его идентификатору.</summary>
    /// <param name="id">Идентификатор коммита.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденный коммит или <c>null</c>.</returns>
    public async Task<Commit?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return await commitRepository.GetByIdAsync(id, cancellationToken);
    }

    /// <summary>Возвращает коммит проекта по точному хэшу.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="commitHash">Хэш (SHA) коммита.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденный коммит или <c>null</c>.</returns>
    public async Task<Commit?> GetByHashAsync(int projectId, string commitHash, CancellationToken cancellationToken = default)
    {
        return await commitRepository.GetByHashAsync(projectId, commitHash.ToLowerInvariant(), cancellationToken);
    }

    /// <summary>Выполняет поиск коммитов проекта по префиксу хэша.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="hashPrefix">Префикс хэша коммита.</param>
    /// <param name="maxResults">Максимальное количество возвращаемых совпадений.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список найденных коммитов.</returns>
    public async Task<IReadOnlyList<Commit>> FindByHashPrefixAsync(int projectId, string hashPrefix, int maxResults = 2, CancellationToken cancellationToken = default)
    {
        return await commitRepository.FindByHashPrefixAsync(projectId, hashPrefix, maxResults, cancellationToken);
    }

    /// <summary>Возвращает последний коммит указанного проекта.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Последний коммит проекта или <c>null</c>.</returns>
    public async Task<Commit?> GetLatestByProjectIdAsync(int projectId, CancellationToken cancellationToken = default)
    {
        return await commitRepository.GetLatestByProjectIdAsync(projectId, cancellationToken);
    }

    /// <summary>Возвращает постраничный список коммитов проекта.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="page">Номер страницы.</param>
    /// <param name="pageSize">Размер страницы.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Кортеж из списка коммитов текущей страницы и их общего количества.</returns>
    public async Task<(IReadOnlyList<Commit> Items, int TotalCount)> GetByProjectIdAsync(
        int projectId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        return await commitRepository.GetByProjectIdAsync(projectId, page, pageSize, cancellationToken);
    }

    /// <summary>Регистрирует новый коммит для проекта.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="dto">Данные создаваемого коммита.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Созданный коммит или <c>null</c>, если проект не найден.</returns>
    public async Task<Commit?> CreateAsync(
        int projectId,
        CreateCommitDto dto,
        CancellationToken cancellationToken = default)
    {
        var project = await projectRepository.GetByIdAsync(projectId, cancellationToken);

        if (project is null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(dto.CommitUrl) ||
            !SelectorHelper.TryNormalizeGitHubCommitUrl(dto.CommitUrl, out _, out var urlOwner, out var urlRepo, out var requestedSha))
        {
            throw new ArgumentException(
                "Некорректный URL коммита GitHub. Ожидается формат https://github.com/{owner}/{repo}/commit/{sha}.",
                nameof(dto));
        }

        if (!SelectorHelper.TryNormalizeGitHubRepoUrl(project.RepoUrl, out var normalizedRepoUrl, out var repoOwner, out var repoName))
        {
            throw new GitHubIntegrationException(
                GitHubErrorKind.InvalidRepoUrl,
                "Некорректный URL репозитория GitHub в настройках проекта.");
        }

        if (!string.Equals(urlOwner, repoOwner, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(urlRepo, repoName, StringComparison.OrdinalIgnoreCase))
        {
            throw new GitHubIntegrationException(
                GitHubErrorKind.InvalidRepoUrl,
                "URL коммита не принадлежит репозиторию выбранного проекта.");
        }

        var normalizedCommitHash = requestedSha;
        var isFullShaRequest = normalizedCommitHash.Length == 40 || normalizedCommitHash.Length == 64;

        if (isFullShaRequest)
        {
            var preCheckExisting = await commitRepository.GetByHashAsync(
                projectId,
                normalizedCommitHash,
                cancellationToken);

            if (preCheckExisting is not null)
            {
                throw new CommitAlreadyExistsException("Коммит с таким хэшем уже существует в проекте.");
            }
        }

        if (gitHubService is null || gitHubCredentialService is null)
        {
            throw new InvalidOperationException("Сервисы интеграции с GitHub не настроены для проверки коммита.");
        }

        var pat = await gitHubCredentialService.GetUserTokenAsync(project.OwnerId, cancellationToken);
        if (string.IsNullOrWhiteSpace(pat))
        {
            throw new GitHubIntegrationException(
                GitHubErrorKind.TokenRequired,
                "У владельца проекта не настроен персональный токен GitHub (PAT).");
        }

        var repoInfo = await gitHubService.GetRepositoryInfoAsync(normalizedRepoUrl, pat, cancellationToken);
        if (repoInfo is null || string.IsNullOrWhiteSpace(repoInfo.RepositoryId))
        {
            throw new GitHubIntegrationException(
                GitHubErrorKind.RepoNotFound,
                "Не удалось подтвердить существование репозитория на GitHub.");
        }

        var expectedFullName = $"{repoOwner}/{repoName}";
        if (string.IsNullOrWhiteSpace(repoInfo.FullName) ||
            !string.Equals(repoInfo.FullName.Trim(), expectedFullName, StringComparison.OrdinalIgnoreCase))
        {
            throw new GitHubIntegrationException(
                GitHubErrorKind.RepoNotFound,
                "Идентичность репозитория GitHub не соответствует сохранённому проекту.");
        }

        var ghCommit = await gitHubService.GetCommitAsync(normalizedRepoUrl, normalizedCommitHash, pat, cancellationToken);
        if (ghCommit is null)
        {
            return null;
        }

        var ghSha = ghCommit.Hash.Trim().ToLowerInvariant();
        if (!SelectorHelper.IsHexString(ghSha) || (ghSha.Length != 40 && ghSha.Length != 64))
        {
            throw new GitHubIntegrationException(
                GitHubErrorKind.ServiceUnavailable,
                "GitHub API вернул некорректный SHA коммита.");
        }

        var shaMatches = isFullShaRequest
            ? string.Equals(ghSha, normalizedCommitHash, StringComparison.Ordinal)
            : ghSha.StartsWith(normalizedCommitHash, StringComparison.Ordinal);

        if (!shaMatches)
        {
            throw new GitHubIntegrationException(
                GitHubErrorKind.ServiceUnavailable,
                "SHA коммита в ответе GitHub API не соответствует запрошенному.");
        }

        if (!ghCommit.Date.HasValue)
        {
            throw new GitHubIntegrationException(
                GitHubErrorKind.ServiceUnavailable,
                "GitHub API не вернул дату коммита.");
        }

        if (string.IsNullOrWhiteSpace(ghCommit.HtmlUrl) ||
            !SelectorHelper.TryNormalizeGitHubCommitUrl(ghCommit.HtmlUrl, out var canonicalUrl, out var commitOwner, out var commitRepo, out var commitSha) ||
            !string.Equals(commitOwner, repoOwner, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(commitRepo, repoName, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(commitSha, ghSha, StringComparison.OrdinalIgnoreCase))
        {
            throw new GitHubIntegrationException(
                GitHubErrorKind.ServiceUnavailable,
                "URL коммита в ответе GitHub API не соответствует репозиторию проекта.");
        }

        var confirmedCommitDate = ghCommit.Date.Value.ToUniversalTime();
        var confirmedMessage = ghCommit.Message;
        var confirmedParents = ghCommit.ParentHashes.ToArray();

        var existingCommit = await commitRepository.GetByHashAsync(
            projectId,
            ghSha,
            cancellationToken);

        if (existingCommit is not null)
        {
            throw new CommitAlreadyExistsException("Коммит с таким хэшем уже существует в проекте.");
        }

        var commit = new Commit
        {
            ProjectId = projectId,
            CommitHash = ghSha,
            CommitDate = confirmedCommitDate,
            Message = confirmedMessage,
            ParentHashes = confirmedParents,
            IsVerified = true,
            GitHubUrl = canonicalUrl
        };

        await commitRepository.AddAsync(commit, cancellationToken);

        return commit;
    }

    /// <summary>
    /// Разрешает строковый селектор коммита (ID, хэш, префикс хэша, сообщение, URL или <c>sel_</c>) в рамках проекта.
    /// </summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="commitSelector">Строковый селектор коммита.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Результат разрешения селектора с найденным коммитом либо описанием ошибки.</returns>
    public async Task<SelectorResolutionResult<Commit>> ResolveCommitAsync(
        int projectId,
        string commitSelector,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(commitSelector))
        {
            return SelectorResolutionResult<Commit>.Failure(
                400,
                "Ошибка валидации",
                "Селектор коммита не может быть пустым.",
                "VALIDATION_FAILED");
        }

        var trimmed = commitSelector.Trim();

        if (trimmed.StartsWith(SelectorHelper.SelPrefix, StringComparison.Ordinal))
        {
            if (!SelectorHelper.TryDecodeSelSelector(trimmed, out var decodedValue, out var decodeError))
            {
                return SelectorResolutionResult<Commit>.Failure(
                    400,
                    "Ошибка валидации",
                    decodeError ?? "Некорректный Base64Url-селектор значения.",
                    "VALIDATION_FAILED");
            }

            // Декодированное значение — исходный селектор; повторная обработка url_-формата не выполняется.
            return await ResolvePlainCommitAsync(projectId, decodedValue, cancellationToken);
        }

        if (trimmed.StartsWith(SelectorHelper.UrlPrefix, StringComparison.Ordinal))
        {
            if (!SelectorHelper.TryDecodeUrlSelector(trimmed, out var decodedUrl, out var decodeError))
            {
                return SelectorResolutionResult<Commit>.Failure(
                    400,
                    "Ошибка валидации",
                    decodeError ?? "Некорректный Base64Url-селектор URL.",
                    "VALIDATION_FAILED");
            }

            if (!SelectorHelper.TryNormalizeGitHubCommitUrl(decodedUrl, out var normalizedUrl, out var urlOwner, out var urlRepo, out _))
            {
                return SelectorResolutionResult<Commit>.Failure(
                    400,
                    "Ошибка валидации",
                    "Некорректный URL коммита GitHub.",
                    "VALIDATION_FAILED");
            }

            if (!await IsUrlMatchingProjectAsync(projectId, urlOwner, urlRepo, cancellationToken))
            {
                return SelectorResolutionResult<Commit>.Failure(
                    404,
                    "Ресурс не найден",
                    "Коммит не найден в репозитории проекта.",
                    "COMMIT_NOT_FOUND");
            }

            var byUrl = await commitRepository.FindByGitHubUrlAsync(projectId, normalizedUrl, cancellationToken);
            return ValidateCommitMatch(byUrl, "COMMIT_SELECTOR_AMBIGUOUS", "Указанный URL коммита соответствует нескольким коммитам проекта.");
        }

        return await ResolvePlainCommitAsync(projectId, trimmed, cancellationToken);
    }

    private async Task<SelectorResolutionResult<Commit>> ResolvePlainCommitAsync(
        int projectId,
        string value,
        CancellationToken cancellationToken)
    {
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0)
        {
            var byId = await commitRepository.GetByIdForProjectAsync(projectId, id, cancellationToken);
            return byId is not null
                ? SelectorResolutionResult<Commit>.Success(byId)
                : SelectorResolutionResult<Commit>.Failure(
                    404,
                    "Ресурс не найден",
                    "Коммит не найден.",
                    "COMMIT_NOT_FOUND");
        }

        if (SelectorHelper.IsHexString(value))
        {
            if (value.Length == 40 || value.Length == 64)
            {
                var byFullHash = await commitRepository.GetByHashAsync(projectId, value.ToLowerInvariant(), cancellationToken);
                return byFullHash is not null
                    ? SelectorResolutionResult<Commit>.Success(byFullHash)
                    : SelectorResolutionResult<Commit>.Failure(
                        404,
                        "Ресурс не найден",
                        "Коммит не найден.",
                        "COMMIT_NOT_FOUND");
            }

            if (value.Length >= 4 && value.Length < 7)
            {
                return SelectorResolutionResult<Commit>.Failure(
                    400,
                    "Ошибка валидации",
                    "Короткий SHA коммита должен содержать не менее 7 шестнадцатеричных символов.",
                    "VALIDATION_FAILED");
            }

            if (value.Length >= 7 && value.Length < 64)
            {
                var byPrefix = await commitRepository.FindByHashPrefixAsync(projectId, value, 2, cancellationToken);
                if (byPrefix.Count == 1)
                {
                    return SelectorResolutionResult<Commit>.Success(byPrefix[0]);
                }

                if (byPrefix.Count > 1)
                {
                    return SelectorResolutionResult<Commit>.Failure(
                        409,
                        "Конфликт данных",
                        "Указанный префикс хэша коммита соответствует нескольким коммитам проекта.",
                        "COMMIT_HASH_AMBIGUOUS");
                }

                return SelectorResolutionResult<Commit>.Failure(
                    404,
                    "Ресурс не найден",
                    "Коммит не найден.",
                    "COMMIT_NOT_FOUND");
            }
        }

        var byMessage = await commitRepository.FindByExactMessageAsync(projectId, value, cancellationToken);
        if (byMessage.Count > 0)
        {
            return ValidateCommitMatch(byMessage, "COMMIT_SELECTOR_AMBIGUOUS", "Указанное сообщение коммита соответствует нескольким коммитам проекта.");
        }

        if (SelectorHelper.TryNormalizeGitHubCommitUrl(value, out var directNormalizedUrl, out var directOwner, out var directRepo, out _))
        {
            if (!await IsUrlMatchingProjectAsync(projectId, directOwner, directRepo, cancellationToken))
            {
                return SelectorResolutionResult<Commit>.Failure(
                    404,
                    "Ресурс не найден",
                    "Коммит не найден в репозитории проекта.",
                    "COMMIT_NOT_FOUND");
            }

            var byDirectUrl = await commitRepository.FindByGitHubUrlAsync(projectId, directNormalizedUrl, cancellationToken);
            return ValidateCommitMatch(byDirectUrl, "COMMIT_SELECTOR_AMBIGUOUS", "Указанный URL коммита соответствует нескольким коммитам проекта.");
        }

        return SelectorResolutionResult<Commit>.Failure(
            404,
            "Ресурс не найден",
            "Коммит не найден.",
            "COMMIT_NOT_FOUND");
    }

    private static SelectorResolutionResult<Commit> ValidateCommitMatch(
        IReadOnlyList<Commit> matches,
        string ambiguousErrorCode,
        string ambiguousDetail)
    {
        if (matches.Count == 0)
        {
            return SelectorResolutionResult<Commit>.Failure(
                404,
                "Ресурс не найден",
                "Коммит не найден.",
                "COMMIT_NOT_FOUND");
        }

        if (matches.Count > 1)
        {
            return SelectorResolutionResult<Commit>.Failure(
                409,
                "Конфликт данных",
                ambiguousDetail,
                ambiguousErrorCode);
        }

        return SelectorResolutionResult<Commit>.Success(matches[0]);
    }

    private async Task<bool> IsUrlMatchingProjectAsync(
        int projectId,
        string urlOwner,
        string urlRepo,
        CancellationToken cancellationToken)
    {
        var project = await projectRepository.GetByIdAsync(projectId, cancellationToken);
        if (project is null || string.IsNullOrWhiteSpace(project.RepoUrl))
        {
            return false;
        }

        if (!SelectorHelper.TryNormalizeGitHubRepoUrl(project.RepoUrl, out _, out var projectOwner, out var projectRepo))
        {
            return false;
        }

        return string.Equals(projectOwner, urlOwner, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(projectRepo, urlRepo, StringComparison.OrdinalIgnoreCase);
    }
}
