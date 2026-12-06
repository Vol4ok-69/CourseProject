using System.Globalization;
using System.Net;

namespace NetScope.Cli.Api.Http;

public sealed class ApiError
{
    public required HttpStatusCode StatusCode { get; init; }

    public string? Type { get; init; }

    public string? Title { get; init; }

    public string? Detail { get; init; }

    public string? Instance { get; init; }

    public string? Code { get; init; }

    public string? TraceId { get; init; }

    public Dictionary<string, string[]>? Errors { get; init; }

    public string? RetryAfter { get; init; }

    public string? RawContent { get; init; }

    public string GetMessage()
    {
        var statusCode = (int)StatusCode;
        var baseMessage = IsSafeApiCode(Code)
            ? $"Запрос к API завершился ошибкой (HTTP {statusCode}, код {Code})."
            : $"Запрос к API завершился ошибкой (HTTP {statusCode}).";

        if (StatusCode == HttpStatusCode.TooManyRequests &&
            TryFormatRetryAfter(RetryAfter, out var retryHint))
        {
            return $"{baseMessage} {retryHint}";
        }

        return baseMessage;
    }

    private static bool TryFormatRetryAfter(string? retryAfter, out string retryHint)
    {
        retryHint = string.Empty;

        if (string.IsNullOrWhiteSpace(retryAfter))
        {
            return false;
        }

        var trimmed = retryAfter.Trim();

        if (int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds >= 0)
        {
            retryHint = seconds == 1
                ? "Повторите запрос через 1 секунду."
                : $"Повторите запрос через {seconds} секунд.";
            return true;
        }

        if (DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var retryAt))
        {
            retryHint = $"Повторите запрос после {retryAt:yyyy-MM-dd HH:mm:ss} UTC.";
            return true;
        }

        return false;
    }

    private static bool IsSafeApiCode(string? code)
    {
        if (string.IsNullOrEmpty(code) || code.Length > 64)
        {
            return false;
        }

        foreach (var ch in code)
        {
            if (ch is not ((>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_'))
            {
                return false;
            }
        }

        return true;
    }
}
