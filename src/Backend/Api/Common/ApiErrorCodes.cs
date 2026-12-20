namespace NetScope.Backend.Api.Common;

/// <summary>
/// Содержит стабильные машиночитаемые коды ошибок API в формате SCREAMING_SNAKE_CASE.
/// </summary>
public static class ApiErrorCodes
{
    /// <summary>Ошибка валидации входных данных.</summary>
    public const string ValidationFailed = "VALIDATION_FAILED";

    /// <summary>Некорректный URL репозитория GitHub.</summary>
    public const string InvalidRepoUrl = "INVALID_REPO_URL";

    /// <summary>Превышен лимит размера ZIP-архива репозитория.</summary>
    public const string ArchiveLimitExceeded = "ARCHIVE_LIMIT_EXCEEDED";

    /// <summary>Неверные учетные данные пользователя.</summary>
    public const string InvalidCredentials = "INVALID_CREDENTIALS";

    /// <summary>Неверный текущий пароль пользователя.</summary>
    public const string InvalidPassword = "INVALID_PASSWORD";

    /// <summary>Пользователь не аутентифицирован или токен недействителен.</summary>
    public const string Unauthorized = "UNAUTHORIZED";

    /// <summary>Доступ к запрашиваемому ресурсу запрещен.</summary>
    public const string Forbidden = "FORBIDDEN";

    /// <summary>Пользователь не найден.</summary>
    public const string UserNotFound = "USER_NOT_FOUND";

    /// <summary>Проект не найден.</summary>
    public const string ProjectNotFound = "PROJECT_NOT_FOUND";

    /// <summary>Коммит не найден.</summary>
    public const string CommitNotFound = "COMMIT_NOT_FOUND";

    /// <summary>Анализ не найден.</summary>
    public const string AnalysisNotFound = "ANALYSIS_NOT_FOUND";

    /// <summary>Правило анализа не найдено.</summary>
    public const string RuleNotFound = "RULE_NOT_FOUND";

    /// <summary>Роль пользователя не найдена.</summary>
    public const string RoleNotFound = "ROLE_NOT_FOUND";

    /// <summary>Репозиторий GitHub не найден.</summary>
    public const string GitHubRepoNotFound = "GITHUB_REPO_NOT_FOUND";

    /// <summary>Пользователь с таким именем уже существует.</summary>
    public const string UsernameAlreadyExists = "USERNAME_ALREADY_EXISTS";

    /// <summary>Проект с таким именем уже существует у пользователя.</summary>
    public const string ProjectNameDuplicate = "PROJECT_NAME_DUPLICATE";

    /// <summary>Коммит с таким хэшем уже существует в проекте.</summary>
    public const string CommitAlreadyExists = "COMMIT_ALREADY_EXISTS";

    /// <summary>Невозможно удалить пользователя, так как у него есть проекты.</summary>
    public const string UserHasProjects = "USER_HAS_PROJECTS";

    /// <summary>Запрещено изменение роли или удаление последнего администратора.</summary>
    public const string LastAdminProtected = "LAST_ADMIN_PROTECTED";

    /// <summary>Анализ для данного коммита уже находится в очереди или выполняется.</summary>
    public const string AnalysisAlreadyQueued = "ANALYSIS_ALREADY_QUEUED";

    /// <summary>Нельзя удалить анализ, пока он находится в очереди или выполняется.</summary>
    public const string AnalysisInProgress = "ANALYSIS_IN_PROGRESS";

    /// <summary>Один или оба сравниваемых анализа не завершены (статус отличается от Completed).</summary>
    public const string AnalysisNotCompleted = "ANALYSIS_NOT_COMPLETED";

    /// <summary>Синхронизация проекта с GitHub уже выполняется.</summary>
    public const string SyncAlreadyInProgress = "SYNC_ALREADY_IN_PROGRESS";

    /// <summary>Контрольная точка синхронизации проекта была изменена другим процессом.</summary>
    public const string SyncCheckpointChanged = "SYNC_CHECKPOINT_CHANGED";

    /// <summary>GitHub API вернул неполную историю коммитов.</summary>
    public const string GitHubIncompleteHistory = "GITHUB_INCOMPLETE_HISTORY";

    /// <summary>Превышен лимит запросов к GitHub API (Rate Limit).</summary>
    public const string GitHubRateLimited = "GITHUB_RATE_LIMITED";

    /// <summary>Превышен лимит частоты запросов к API (Rate Limit).</summary>
    public const string RateLimitExceeded = "RATE_LIMIT_EXCEEDED";

    /// <summary>Доступ к репозиторию GitHub запрещен.</summary>
    public const string GitHubAccessDenied = "GITHUB_ACCESS_DENIED";

    /// <summary>Персональный токен GitHub недействителен или отозван.</summary>
    public const string GitHubTokenExpired = "GITHUB_TOKEN_EXPIRED";

    /// <summary>У владельца проекта не настроен персональный токен GitHub (PAT).</summary>
    public const string GitHubTokenRequired = "GITHUB_TOKEN_REQUIRED";

    /// <summary>Сервис GitHub недоступен.</summary>
    public const string GitHubServiceUnavailable = "GITHUB_SERVICE_UNAVAILABLE";

    /// <summary>Указанный префикс хэша коммита соответствует нескольким коммитам проекта.</summary>
    public const string CommitHashAmbiguous = "COMMIT_HASH_AMBIGUOUS";

    /// <summary>Указанный селектор проекта соответствует нескольким проектам.</summary>
    public const string ProjectSelectorAmbiguous = "PROJECT_SELECTOR_AMBIGUOUS";

    /// <summary>Указанный селектор коммита соответствует нескольким коммитам проекта.</summary>
    public const string CommitSelectorAmbiguous = "COMMIT_SELECTOR_AMBIGUOUS";

    /// <summary>В проекте отсутствуют коммиты.</summary>
    public const string NoCommitsInProject = "NO_COMMITS_IN_PROJECT";

    /// <summary>Привязка Bot-аккаунта не найдена.</summary>
    public const string BotAccountNotFound = "BOT_ACCOUNT_NOT_FOUND";

    /// <summary>Токен привязки Bot недействителен или не найден.</summary>
    public const string InvalidBotLinkToken = "INVALID_BOT_LINK_TOKEN";

    /// <summary>Срок действия токена привязки Bot истёк.</summary>
    public const string BotLinkTokenExpired = "BOT_LINK_TOKEN_EXPIRED";

    /// <summary>Токен привязки Bot уже был использован.</summary>
    public const string BotLinkTokenAlreadyUsed = "BOT_LINK_TOKEN_ALREADY_USED";

    /// <summary>Токен привязки Bot был отозван.</summary>
    public const string BotLinkTokenRevoked = "BOT_LINK_TOKEN_REVOKED";

    /// <summary>У пользователя NetScope уже привязан другой Bot-аккаунт.</summary>
    public const string BotAccountAlreadyLinked = "BOT_ACCOUNT_ALREADY_LINKED";

    /// <summary>Внешний Bot-аккаунт уже привязан к другому пользователю NetScope.</summary>
    public const string BotUserAlreadyLinked = "BOT_USER_ALREADY_LINKED";

    /// <summary>Уведомление Bot Outbox не найдено.</summary>
    public const string BotNotificationNotFound = "BOT_NOTIFICATION_NOT_FOUND";

    /// <summary>Уведомление Bot Outbox не находится в обработке с указанным токеном захвата.</summary>
    public const string BotNotificationClaimConflict = "BOT_NOTIFICATION_CLAIM_CONFLICT";

    /// <summary>Внутренняя непредвиденная ошибка сервера.</summary>
    public const string InternalServerError = "INTERNAL_SERVER_ERROR";
}
