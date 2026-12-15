using System.Text.RegularExpressions;

namespace NetScope.Backend.Application.Services;

/// <summary>
/// Единый санитайзер технических сообщений об ошибках для исходящих уведомлений Bot.
/// Исключает секреты, токены, строки подключения, внутренние IP, абсолютные пути и стек вызовов.
/// </summary>
public static partial class BotErrorSanitizer
{
    /// <summary>Максимальная длина сохранённого или переданного в Payload описания ошибки.</summary>
    public const int MaxErrorLength = 500;

    /// <summary>Обобщённое сообщение при обнаружении чувствительных данных в исходном тексте ошибки.</summary>
    public const string RedactedSensitiveErrorMessage = "Ошибка доставки уведомления (детали скрыты по требованиям безопасности).";

    /// <summary>
    /// Очищает и ограничивает длину диагностического сообщения об ошибке.
    /// </summary>
    /// <param name="rawError">Исходное сообщение об ошибке.</param>
    /// <returns>Безопасная усечённая строка или <c>null</c>, если входная строка пуста.</returns>
    public static string? Sanitize(string? rawError)
    {
        if (string.IsNullOrWhiteSpace(rawError))
        {
            return null;
        }

        var message = StripStackTrace(rawError).Trim();
        if (string.IsNullOrWhiteSpace(message))
        {
            return null;
        }

        if (ContainsSensitiveData(message))
        {
            return RedactedSensitiveErrorMessage;
        }

        message = TelegramBotTokenRegex().Replace(message, "bot[REDACTED]");
        message = StartTokenQueryRegex().Replace(message, "$1[REDACTED]");
        message = JwtTokenRegex().Replace(message, "[JWT_REDACTED]");
        message = WindowsPathWithFileRegex().Replace(message, "$1");
        message = WindowsPathRegex().Replace(message, "[путь]");
        message = UnixPathWithFileRegex().Replace(message, "$1");
        message = UnixPathRegex().Replace(message, "[путь]");
        message = UncPathRegex().Replace(message, "[путь]");

        message = message.Trim();
        if (message.Length > MaxErrorLength)
        {
            message = message[..MaxErrorLength];
        }

        return message;
    }

    private static string StripStackTrace(string message)
    {
        string[] markers = ["\n   at ", "\r\n   at ", "\n   в ", "\r\n   в "];
        var earliestIndex = -1;

        foreach (var marker in markers)
        {
            var index = message.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index >= 0 && (earliestIndex < 0 || index < earliestIndex))
            {
                earliestIndex = index;
            }
        }

        return earliestIndex >= 0 ? message[..earliestIndex].Trim() : message;
    }

    private static bool ContainsSensitiveData(string message)
    {
        string[] sensitivePatterns =
        [
            "ghp_",
            "github_pat_",
            "gho_",
            "ghu_",
            "ghs_",
            "ghr_",
            "connectionstring",
            "host=",
            "server=",
            "database=",
            "password=",
            "user id=",
            "username=",
            "ssl mode=",
            "x-netscope-bot-key",
            "authorization:",
            "bearer ",
            "stack trace",
            "stacktrace",
            "at System."
        ];

        foreach (var pattern in sensitivePatterns)
        {
            if (message.Contains(pattern, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        if (PrivateIpRegex().IsMatch(message) || KeyValueSecretRegex().IsMatch(message))
        {
            return true;
        }

        return false;
    }

    [GeneratedRegex(@"\b(?:10\.\d{1,3}|192\.168\.\d{1,3}|172\.(?:1[6-9]|2\d|3[0-1]))\.\d{1,3}\.\d{1,3}\b", RegexOptions.CultureInvariant)]
    private static partial Regex PrivateIpRegex();

    [GeneratedRegex(@"\b(?:password|pwd|secret|api[_-]?key|private[_-]?key|access[_-]?token|refresh[_-]?token|credentials)\s*[:=]\s*\S+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex KeyValueSecretRegex();

    [GeneratedRegex(@"\beyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\b", RegexOptions.CultureInvariant)]
    private static partial Regex JwtTokenRegex();

    [GeneratedRegex(@"\bbot\d{5,}:[A-Za-z0-9_-]{20,}\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TelegramBotTokenRegex();

    [GeneratedRegex(@"([?&]start=)[^&\s]+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex StartTokenQueryRegex();

    [GeneratedRegex(@"[A-Za-z]:\\[^:\r\n\t()]+?\\([a-zA-Z0-9_.-]+\.[a-zA-Z0-9]+)", RegexOptions.CultureInvariant)]
    private static partial Regex WindowsPathWithFileRegex();

    [GeneratedRegex(@"[A-Za-z]:\\[^:\r\n\t()]+", RegexOptions.CultureInvariant)]
    private static partial Regex WindowsPathRegex();

    [GeneratedRegex(@"/(?:Users|home|var|tmp|etc|opt|usr|app|srv|root)/[^:\r\n\t()]+?/([a-zA-Z0-9_.-]+\.[a-zA-Z0-9]+)", RegexOptions.CultureInvariant)]
    private static partial Regex UnixPathWithFileRegex();

    [GeneratedRegex(@"/(?:Users|home|var|tmp|etc|opt|usr|app|srv|root)/[^:\r\n\t()]+", RegexOptions.CultureInvariant)]
    private static partial Regex UnixPathRegex();

    [GeneratedRegex(@"\\\\[^:\r\n\t()]+", RegexOptions.CultureInvariant)]
    private static partial Regex UncPathRegex();
}
