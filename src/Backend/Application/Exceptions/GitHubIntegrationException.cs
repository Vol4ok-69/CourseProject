using System.Net;

namespace NetScope.Backend.Application.Exceptions;

/// <summary>
/// Категория ограничения запросов GitHub API (Rate Limit).
/// </summary>
public enum GitHubRateLimitCategory
{
    /// <summary>Ограничение запросов не применялось.</summary>
    None = 0,

    /// <summary>
    /// Исчерпана часовая квота запросов (Primary Rate Limit: x-ratelimit-remaining == 0).
    /// </summary>
    PrimaryQuotaExceeded = 1,

    /// <summary>
    /// Сработало вторичное ограничение по частоте или параллелизму (Secondary Rate Limit: burst/concurrency/abuse).
    /// </summary>
    SecondaryAbuseTriggered = 2
}

/// <summary>
/// Категория ошибки интеграции с внешним API GitHub.
/// </summary>
public enum GitHubErrorKind
{
    /// <summary>Некорректный формат URL репозитория.</summary>
    InvalidRepoUrl,

    /// <summary>Репозиторий не найден или является приватным.</summary>
    RepoNotFound,

    /// <summary>Превышен лимит запросов к GitHub API (Rate Limit).</summary>
    RateLimited,

    /// <summary>Доступ к репозиторию запрещен (SSO, ограничения организации).</summary>
    AccessDenied,

    /// <summary>Сервис GitHub недоступен, сбой сети или таймаут.</summary>
    ServiceUnavailable,

    /// <summary>Персональный токен GitHub недействителен или отозван.</summary>
    TokenExpired,

    /// <summary>У владельца проекта не настроен персональный токен доступа GitHub (PAT).</summary>
    TokenRequired
}

/// <summary>
/// Исключение, возникающее при ошибках взаимодействия с внешним сервисом GitHub.
/// </summary>
public class GitHubIntegrationException : Exception
{
    /// <summary>Категория ошибки интеграции с GitHub.</summary>
    public GitHubErrorKind Kind { get; }

    /// <summary>HTTP-статус ответа GitHub API, если запрос дошёл до сервера.</summary>
    public HttpStatusCode? StatusCode { get; init; }

    /// <summary>Категория ограничения запросов (Rate Limit), если применимо.</summary>
    public GitHubRateLimitCategory RateLimitCategory { get; init; } = GitHubRateLimitCategory.None;

    /// <summary>Рекомендуемая задержка перед повторным запросом, вычисленная из заголовков ответа.</summary>
    public TimeSpan? RetryAfterDelay { get; init; }

    /// <summary>Время сброса квоты запросов в формате UTC.</summary>
    public DateTimeOffset? ResetTimeUtc { get; init; }

    /// <summary>Время на сервере GitHub в формате UTC, полученное из заголовка <c>Date</c>.</summary>
    public DateTimeOffset? ServerDateUtc { get; init; }

    /// <summary>Признак того, что заголовки ограничения запросов содержали некорректные значения.</summary>
    public bool HasInvalidHeaders { get; init; }

    /// <summary>
    /// Безопасные диагностические заголовки ответа GitHub API (allow-list).
    /// Исключает любые токены, авторизацию и персональные данные.
    /// </summary>
    public IReadOnlyDictionary<string, string>? HeaderDiagnostics { get; init; }

    /// <summary>
    /// Признак того, что исключение вызвано ограничением запросов (Rate Limit).
    /// </summary>
    public bool IsRateLimit => Kind == GitHubErrorKind.RateLimited || RateLimitCategory != GitHubRateLimitCategory.None;

    /// <summary>
    /// Инициализирует исключение интеграции с GitHub с указанием категории ошибки и сообщения.
    /// </summary>
    /// <param name="kind">Категория ошибки интеграции.</param>
    /// <param name="message">Текст сообщения об ошибке.</param>
    /// <param name="innerException">Внутреннее исключение, вызвавшее ошибку.</param>
    public GitHubIntegrationException(GitHubErrorKind kind, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Kind = kind;
    }

    /// <summary>
    /// Инициализирует исключение интеграции с GitHub со статусом <see cref="GitHubErrorKind.ServiceUnavailable"/>.
    /// </summary>
    /// <param name="message">Текст сообщения об ошибке.</param>
    /// <param name="statusCode">HTTP-статус ответа, если он известен.</param>
    /// <param name="innerException">Внутреннее исключение, вызвавшее ошибку.</param>
    public GitHubIntegrationException(string message, HttpStatusCode? statusCode = null, Exception? innerException = null)
        : this(GitHubErrorKind.ServiceUnavailable, message, innerException)
    {
        StatusCode = statusCode;
    }
}
