namespace NetScope.Backend.Api.Common;

/// <summary>
/// Параметры конфигурации ограничений частоты запросов (Rate Limiting).
/// </summary>
public sealed class RateLimitingOptions
{
    /// <summary>Имя секции конфигурации.</summary>
    public const string SectionName = "RateLimiting";

    /// <summary>Максимальное число токенов в корзине для политики аутентификации по умолчанию.</summary>
    public const int DefaultAuthTokenLimit = 10;

    /// <summary>Количество токенов, пополняемых за период для политики аутентификации по умолчанию.</summary>
    public const int DefaultAuthTokensPerPeriod = 1;

    /// <summary>Период пополнения корзины для политики аутентификации по умолчанию (в секундах).</summary>
    public const int DefaultAuthReplenishmentPeriodSeconds = 1;

    /// <summary>Максимальное число токенов в корзине для политики Bot-интеграции по умолчанию.</summary>
    public const int DefaultBotTokenLimit = 60;

    /// <summary>Количество токенов, пополняемых за период для политики Bot-интеграции по умолчанию.</summary>
    public const int DefaultBotTokensPerPeriod = 10;

    /// <summary>Период пополнения корзины для политики Bot-интеграции по умолчанию (в секундах).</summary>
    public const int DefaultBotReplenishmentPeriodSeconds = 1;

    /// <summary>Максимальное число токенов в корзине для политики аутентификации.</summary>
    public int AuthTokenLimit { get; init; } = DefaultAuthTokenLimit;

    /// <summary>Количество токенов, пополняемых за период для политики аутентификации.</summary>
    public int AuthTokensPerPeriod { get; init; } = DefaultAuthTokensPerPeriod;

    /// <summary>Период пополнения корзины для политики аутентификации (в секундах).</summary>
    public int AuthReplenishmentPeriodSeconds { get; init; } = DefaultAuthReplenishmentPeriodSeconds;

    /// <summary>Максимальное число токенов в корзине для политики Bot-интеграции.</summary>
    public int BotTokenLimit { get; init; } = DefaultBotTokenLimit;

    /// <summary>Количество токенов, пополняемых за период для политики Bot-интеграции.</summary>
    public int BotTokensPerPeriod { get; init; } = DefaultBotTokensPerPeriod;

    /// <summary>Период пополнения корзины для политики Bot-интеграции (в секундах).</summary>
    public int BotReplenishmentPeriodSeconds { get; init; } = DefaultBotReplenishmentPeriodSeconds;

    /// <summary>
    /// Проверяет корректность и нормализует параметры ограничения частоты запросов.
    /// </summary>
    /// <param name="authTokenLimit">Лимит токенов для политики аутентификации (1..10000).</param>
    /// <param name="authTokensPerPeriod">Токенов за период для политики аутентификации (1..10000).</param>
    /// <param name="authReplenishmentPeriodSeconds">Период пополнения для политики аутентификации в секундах (1..3600).</param>
    /// <param name="botTokenLimit">Лимит токенов для политики Bot-интеграции (1..10000).</param>
    /// <param name="botTokensPerPeriod">Токенов за период для политики Bot-интеграции (1..10000).</param>
    /// <param name="botReplenishmentPeriodSeconds">Период пополнения для политики Bot-интеграции в секундах (1..3600).</param>
    /// <returns>Проверенный экземпляр <see cref="RateLimitingOptions"/>.</returns>
    public static RateLimitingOptions CreateAndValidate(
        int? authTokenLimit = null,
        int? authTokensPerPeriod = null,
        int? authReplenishmentPeriodSeconds = null,
        int? botTokenLimit = null,
        int? botTokensPerPeriod = null,
        int? botReplenishmentPeriodSeconds = null)
    {
        return new RateLimitingOptions
        {
            AuthTokenLimit = ValidateRange(authTokenLimit, DefaultAuthTokenLimit, 1, 10000, "RateLimiting:AuthTokenLimit"),
            AuthTokensPerPeriod = ValidateRange(authTokensPerPeriod, DefaultAuthTokensPerPeriod, 1, 10000, "RateLimiting:AuthTokensPerPeriod"),
            AuthReplenishmentPeriodSeconds = ValidateRange(authReplenishmentPeriodSeconds, DefaultAuthReplenishmentPeriodSeconds, 1, 3600, "RateLimiting:AuthReplenishmentPeriodSeconds"),
            BotTokenLimit = ValidateRange(botTokenLimit, DefaultBotTokenLimit, 1, 10000, "RateLimiting:BotTokenLimit"),
            BotTokensPerPeriod = ValidateRange(botTokensPerPeriod, DefaultBotTokensPerPeriod, 1, 10000, "RateLimiting:BotTokensPerPeriod"),
            BotReplenishmentPeriodSeconds = ValidateRange(botReplenishmentPeriodSeconds, DefaultBotReplenishmentPeriodSeconds, 1, 3600, "RateLimiting:BotReplenishmentPeriodSeconds")
        };
    }

    private static int ValidateRange(int? value, int defaultValue, int min, int max, string key)
    {
        var resolved = value ?? defaultValue;
        if (resolved < min || resolved > max)
        {
            throw new InvalidOperationException(
                $"Параметр конфигурации '{key}' должен находиться в диапазоне от {min} до {max}. " +
                $"Фактическое значение: {resolved}.");
        }

        return resolved;
    }
}
