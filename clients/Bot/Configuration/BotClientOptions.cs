namespace NetScope.Bot.Configuration;

/// <summary>
/// Проверенные параметры конфигурации Bot-клиента NetScope.
/// </summary>
public sealed class BotClientOptions
{
    public const string BotKeyHeaderName = "X-NetScope-Bot-Key";
    public const string BotUserIdHeaderName = "X-NetScope-Bot-User-Id";

    public string TelegramBotToken { get; init; } = string.Empty;

    public Uri BackendBaseUrl { get; init; } = new("http://localhost:5000/");

    public string BackendApiKey { get; init; } = string.Empty;

    public int RequestTimeoutSeconds { get; init; } = 30;

    public int OutboxPollIntervalSeconds { get; init; } = 5;

    public int OutboxBatchSize { get; init; } = 20;

    /// <summary>
    /// Валидирует и нормализует параметры конфигурации, не раскрывая значения секретов в сообщениях ошибок.
    /// </summary>
    public static BotClientOptions CreateAndValidate(
        string? telegramBotToken,
        string? backendBaseUrl,
        string? backendApiKey,
        int? requestTimeoutSeconds = null,
        int? outboxPollIntervalSeconds = null,
        int? outboxBatchSize = null)
    {
        if (string.IsNullOrWhiteSpace(telegramBotToken))
        {
            throw new InvalidOperationException(
                "Не задан токен Telegram Bot API ('Telegram:BotToken' / 'TELEGRAM_BOT_TOKEN').");
        }

        if (string.IsNullOrWhiteSpace(backendApiKey))
        {
            throw new InvalidOperationException(
                "Не задан сервисный ключ Backend ('Backend:ApiKey' / 'BOT_API_KEY').");
        }

        var rawUrl = string.IsNullOrWhiteSpace(backendBaseUrl)
            ? "http://localhost:5000"
            : backendBaseUrl.Trim();

        if (!Uri.TryCreate(rawUrl.TrimEnd('/') + "/", UriKind.Absolute, out var parsedUri)
            || (parsedUri.Scheme != Uri.UriSchemeHttp && parsedUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException(
                "Параметр 'Backend:BaseUrl' должен быть корректным абсолютным HTTP/HTTPS URL.");
        }

        var resolvedTimeout = requestTimeoutSeconds ?? 30;
        if (resolvedTimeout is < 5 or > 120)
        {
            throw new InvalidOperationException(
                $"Параметр 'Backend:RequestTimeoutSeconds' должен находиться в диапазоне от 5 до 120 (получено: {resolvedTimeout}).");
        }

        var resolvedPollInterval = outboxPollIntervalSeconds ?? 5;
        if (resolvedPollInterval is < 1 or > 300)
        {
            throw new InvalidOperationException(
                $"Параметр 'Outbox:PollIntervalSeconds' должен находиться в диапазоне от 1 до 300 (получено: {resolvedPollInterval}).");
        }

        var resolvedBatchSize = outboxBatchSize ?? 20;
        if (resolvedBatchSize is < 1 or > 200)
        {
            throw new InvalidOperationException(
                $"Параметр 'Outbox:BatchSize' должен находиться в диапазоне от 1 до 200 (получено: {resolvedBatchSize}).");
        }

        return new BotClientOptions
        {
            TelegramBotToken = telegramBotToken.Trim(),
            BackendBaseUrl = parsedUri,
            BackendApiKey = backendApiKey.Trim(),
            RequestTimeoutSeconds = resolvedTimeout,
            OutboxPollIntervalSeconds = resolvedPollInterval,
            OutboxBatchSize = resolvedBatchSize
        };
    }
}
