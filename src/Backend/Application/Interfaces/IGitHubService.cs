using NetScope.Backend.Application.DTOs;

namespace NetScope.Backend.Application.Interfaces;

/// <summary>
/// Сервис взаимодействия с REST API GitHub для получения метаданных репозиториев и истории коммитов.
/// </summary>
public interface IGitHubService
{
    /// <summary>
    /// Возвращает метаданные репозитория GitHub по его URL.
    /// </summary>
    /// <param name="repositoryUrl">URL репозитория GitHub.</param>
    /// <param name="personalAccessToken">Персональный токен доступа (PAT) для авторизации в GitHub API.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Информация о репозитории (имя, владелец, ветка по умолчанию и др.).</returns>
    Task<GitHubRepositoryInfoDto> GetRepositoryInfoAsync(
        string repositoryUrl,
        string personalAccessToken,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Постранично загружает историю коммитов репозитория начиная с указанного SHA или ветки.
    /// </summary>
    /// <param name="repositoryUrl">URL репозитория GitHub.</param>
    /// <param name="sha">Начальный SHA коммита или имя ветки (если <c>null</c>, используется ветка по умолчанию).</param>
    /// <param name="personalAccessToken">Персональный токен доступа (PAT).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Асинхронный поток страниц со списками коммитов.</returns>
    IAsyncEnumerable<IReadOnlyList<GitHubCommitInfo>> GetCommitPagesAsync(
        string repositoryUrl,
        string? sha,
        string personalAccessToken,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает список коммитов репозитория с использованием персонального токена доступа.
    /// </summary>
    /// <param name="repositoryUrl">URL репозитория GitHub.</param>
    /// <param name="personalAccessToken">Персональный токен доступа (PAT).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список коммитов репозитория.</returns>
    Task<IReadOnlyList<GitHubCommitInfo>> GetCommitsAsync(
        string repositoryUrl,
        string personalAccessToken,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Проверяет действительность токена GitHub и возвращает имя связанного пользователя.
    /// </summary>
    /// <param name="personalAccessToken">Персональный токен доступа (PAT).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Логин пользователя GitHub.</returns>
    Task<string> VerifyTokenAndGetUsernameAsync(
        string personalAccessToken,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает информацию о конкретном коммите по его хэшу.
    /// </summary>
    /// <param name="repositoryUrl">URL репозитория GitHub.</param>
    /// <param name="sha">Хэш коммита.</param>
    /// <param name="personalAccessToken">Персональный токен доступа (PAT).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Метаданные коммита или <c>null</c>, если коммит не найден.</returns>
    Task<GitHubCommitInfo?> GetCommitAsync(
        string repositoryUrl,
        string sha,
        string personalAccessToken,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает список коммитов публичного репозитория без использования пользовательского токена.
    /// </summary>
    /// <param name="repositoryUrl">URL репозитория GitHub.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список коммитов репозитория.</returns>
    Task<IReadOnlyList<GitHubCommitInfo>> GetCommitsAsync(
        string repositoryUrl,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Метаданные коммита, полученные из GitHub API.
/// </summary>
/// <param name="Hash">Хэш (SHA) коммита.</param>
/// <param name="Date">Дата и время создания коммита.</param>
/// <param name="ParentHashes">Список хэшей родительских коммитов.</param>
/// <param name="Message">Сообщение коммита.</param>
/// <param name="HtmlUrl">Веб-ссылка на коммит на GitHub.</param>
public record GitHubCommitInfo(
    string Hash,
    DateTime? Date,
    IReadOnlyList<string> ParentHashes,
    string? Message = null,
    string? HtmlUrl = null)
{
    /// <summary>
    /// Инициализирует запись коммита без списка родителей и дополнительных метаданных.
    /// </summary>
    /// <param name="hash">Хэш (SHA) коммита.</param>
    /// <param name="date">Дата и время создания коммита.</param>
    public GitHubCommitInfo(string hash, DateTime? date)
        : this(hash, date, Array.Empty<string>(), null)
    {
    }
}
