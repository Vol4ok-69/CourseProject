namespace NetScope.Backend.Application.Configuration;

/// <summary>
/// Параметры конфигурации очереди анализа, фоновых воркеров и политики повторных попыток.
/// </summary>
public sealed class AnalysisQueueOptions
{
    /// <summary>Имя секции конфигурации.</summary>
    public const string SectionName = "AnalysisQueue";

    /// <summary>Длительность аренды задачи анализа по умолчанию (в секундах).</summary>
    public const int DefaultLeaseDurationSeconds = 120;

    /// <summary>Интервал опроса очереди при отсутствии задач по умолчанию (в секундах).</summary>
    public const int DefaultPollingDelaySeconds = 2;

    /// <summary>Задержка перед повтором после ошибки цикла воркера по умолчанию (в секундах).</summary>
    public const int DefaultErrorRetryDelaySeconds = 5;

    /// <summary>Интервал фоновой очистки устаревших каталогов по умолчанию (в секундах).</summary>
    public const int DefaultCleanupIntervalSeconds = 60;

    /// <summary>Начальная задержка перед первым запуском очистки по умолчанию (в секундах).</summary>
    public const int DefaultCleanupInitialDelaySeconds = 15;

    /// <summary>Таймаут критических операций финализации и очистки по умолчанию (в секундах).</summary>
    public const int DefaultCriticalOperationTimeoutSeconds = 30;

    /// <summary>Максимальное число попыток выполнения анализа по умолчанию.</summary>
    public const int DefaultMaxAttemptsValue = 3;

    /// <summary>Базовая задержка экспоненциального отката по умолчанию (в секундах).</summary>
    public const int DefaultRetryBaseDelaySeconds = 10;

    /// <summary>Максимальная задержка экспоненциального отката по умолчанию (в секундах).</summary>
    public const int DefaultRetryMaxDelaySeconds = 300;

    /// <summary>Максимальное допустимое время ожидания сброса GitHub Rate Limit по умолчанию (в минутах).</summary>
    public const int DefaultRetryMaxRateLimitWaitMinutes = 15;

    /// <summary>Длительность аренды задачи анализа в секундах.</summary>
    public int LeaseDurationSeconds { get; init; } = DefaultLeaseDurationSeconds;

    /// <summary>Интервал опроса очереди при отсутствии задач в секундах.</summary>
    public int PollingDelaySeconds { get; init; } = DefaultPollingDelaySeconds;

    /// <summary>Задержка перед повтором после ошибки цикла воркера в секундах.</summary>
    public int ErrorRetryDelaySeconds { get; init; } = DefaultErrorRetryDelaySeconds;

    /// <summary>Интервал фоновой очистки устаревших каталогов в секундах.</summary>
    public int CleanupIntervalSeconds { get; init; } = DefaultCleanupIntervalSeconds;

    /// <summary>Начальная задержка перед первым запуском очистки в секундах.</summary>
    public int CleanupInitialDelaySeconds { get; init; } = DefaultCleanupInitialDelaySeconds;

    /// <summary>Таймаут критических операций финализации и очистки в секундах.</summary>
    public int CriticalOperationTimeoutSeconds { get; init; } = DefaultCriticalOperationTimeoutSeconds;

    /// <summary>Максимальное число попыток выполнения анализа по умолчанию.</summary>
    public int DefaultMaxAttempts { get; init; } = DefaultMaxAttemptsValue;

    /// <summary>Базовая задержка экспоненциального отката в секундах.</summary>
    public int RetryBaseDelaySeconds { get; init; } = DefaultRetryBaseDelaySeconds;

    /// <summary>Максимальная задержка экспоненциального отката в секундах.</summary>
    public int RetryMaxDelaySeconds { get; init; } = DefaultRetryMaxDelaySeconds;

    /// <summary>Максимальное допустимое время ожидания сброса GitHub Rate Limit в минутах.</summary>
    public int RetryMaxRateLimitWaitMinutes { get; init; } = DefaultRetryMaxRateLimitWaitMinutes;

    /// <summary>
    /// Проверяет корректность и нормализует параметры очереди анализа.
    /// </summary>
    /// <param name="leaseDurationSeconds">Длительность аренды задачи в секундах (15..3600).</param>
    /// <param name="pollingDelaySeconds">Интервал опроса очереди в секундах (1..300).</param>
    /// <param name="errorRetryDelaySeconds">Задержка после ошибки цикла воркера в секундах (1..300).</param>
    /// <param name="cleanupIntervalSeconds">Интервал очистки каталогов в секундах (10..86400).</param>
    /// <param name="cleanupInitialDelaySeconds">Начальная задержка очистки в секундах (0..600).</param>
    /// <param name="criticalOperationTimeoutSeconds">Таймаут критических операций в секундах (5..300).</param>
    /// <param name="defaultMaxAttempts">Максимальное число попыток анализа (1..20).</param>
    /// <param name="retryBaseDelaySeconds">Базовая задержка повтора в секундах (1..3600).</param>
    /// <param name="retryMaxDelaySeconds">Максимальная задержка повтора в секундах (от RetryBaseDelaySeconds до 86400).</param>
    /// <param name="retryMaxRateLimitWaitMinutes">Максимальное ожидание Rate Limit в минутах (1..120).</param>
    /// <returns>Проверенный экземпляр <see cref="AnalysisQueueOptions"/>.</returns>
    public static AnalysisQueueOptions CreateAndValidate(
        int? leaseDurationSeconds = null,
        int? pollingDelaySeconds = null,
        int? errorRetryDelaySeconds = null,
        int? cleanupIntervalSeconds = null,
        int? cleanupInitialDelaySeconds = null,
        int? criticalOperationTimeoutSeconds = null,
        int? defaultMaxAttempts = null,
        int? retryBaseDelaySeconds = null,
        int? retryMaxDelaySeconds = null,
        int? retryMaxRateLimitWaitMinutes = null)
    {
        var resolvedLeaseDuration = ValidateRange(leaseDurationSeconds, DefaultLeaseDurationSeconds, 15, 3600, "AnalysisQueue:LeaseDurationSeconds");
        var resolvedPollingDelay = ValidateRange(pollingDelaySeconds, DefaultPollingDelaySeconds, 1, 300, "AnalysisQueue:PollingDelaySeconds");
        var resolvedErrorRetryDelay = ValidateRange(errorRetryDelaySeconds, DefaultErrorRetryDelaySeconds, 1, 300, "AnalysisQueue:ErrorRetryDelaySeconds");
        var resolvedCleanupInterval = ValidateRange(cleanupIntervalSeconds, DefaultCleanupIntervalSeconds, 10, 86400, "AnalysisQueue:CleanupIntervalSeconds");
        var resolvedCleanupInitialDelay = ValidateRange(cleanupInitialDelaySeconds, DefaultCleanupInitialDelaySeconds, 0, 600, "AnalysisQueue:CleanupInitialDelaySeconds");
        var resolvedCriticalTimeout = ValidateRange(criticalOperationTimeoutSeconds, DefaultCriticalOperationTimeoutSeconds, 5, 300, "AnalysisQueue:CriticalOperationTimeoutSeconds");
        var resolvedMaxAttempts = ValidateRange(defaultMaxAttempts, DefaultMaxAttemptsValue, 1, 20, "AnalysisQueue:DefaultMaxAttempts");
        var resolvedRetryBaseDelay = ValidateRange(retryBaseDelaySeconds, DefaultRetryBaseDelaySeconds, 1, 3600, "AnalysisQueue:RetryBaseDelaySeconds");
        var resolvedRetryMaxDelay = ValidateRange(retryMaxDelaySeconds, DefaultRetryMaxDelaySeconds, resolvedRetryBaseDelay, 86400, "AnalysisQueue:RetryMaxDelaySeconds");
        var resolvedMaxRateLimitWait = ValidateRange(retryMaxRateLimitWaitMinutes, DefaultRetryMaxRateLimitWaitMinutes, 1, 120, "AnalysisQueue:RetryMaxRateLimitWaitMinutes");

        return new AnalysisQueueOptions
        {
            LeaseDurationSeconds = resolvedLeaseDuration,
            PollingDelaySeconds = resolvedPollingDelay,
            ErrorRetryDelaySeconds = resolvedErrorRetryDelay,
            CleanupIntervalSeconds = resolvedCleanupInterval,
            CleanupInitialDelaySeconds = resolvedCleanupInitialDelay,
            CriticalOperationTimeoutSeconds = resolvedCriticalTimeout,
            DefaultMaxAttempts = resolvedMaxAttempts,
            RetryBaseDelaySeconds = resolvedRetryBaseDelay,
            RetryMaxDelaySeconds = resolvedRetryMaxDelay,
            RetryMaxRateLimitWaitMinutes = resolvedMaxRateLimitWait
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
