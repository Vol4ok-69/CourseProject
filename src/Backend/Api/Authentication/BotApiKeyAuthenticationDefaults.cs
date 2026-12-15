namespace NetScope.Backend.Api.Authentication;

/// <summary>
/// Константы схемы сервисной аутентификации и политики авторизации Bot-клиента.
/// </summary>
public static class BotApiKeyAuthenticationDefaults
{
    /// <summary>Имя схемы аутентификации по сервисному ключу Bot.</summary>
    public const string AuthenticationScheme = "BotApiKey";

    /// <summary>Имя политики авторизации для служебных маршрутов Bot.</summary>
    public const string BotPolicy = "BotPolicy";

    /// <summary>HTTP-заголовок передачи сервисного ключа Bot.</summary>
    public const string HeaderName = "X-NetScope-Bot-Key";

    /// <summary>
    /// Единый HTTP-заголовок передачи внешнего идентификатора пользователя Bot (<c>BotUserId</c>)
    /// для пользовательских операций интеграции Bot.
    /// </summary>
    public const string BotUserIdHeaderName = "X-NetScope-Bot-User-Id";

    /// <summary>Путь конфигурации секретного ключа Bot.</summary>
    public const string ConfigurationKeyPath = "Security:BotApiKey";

    /// <summary>Минимально допустимая длина сервисного ключа Bot.</summary>
    public const int MinimumKeyLength = 16;

    /// <summary>Имя сервисного принципала Bot.</summary>
    public const string ServicePrincipalName = "netscope-bot-service";

    /// <summary>Тип утверждения области действия сервисной аутентификации Bot.</summary>
    public const string ServiceClaimType = "auth_scope";

    /// <summary>Значение утверждения области действия сервисной аутентификации Bot.</summary>
    public const string ServiceClaimValue = "bot_integration";
}
