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

        if (IsSafeApiCode(Code))
        {
            return $"API request failed (HTTP {statusCode}, code {Code}).";
        }

        return $"API request failed (HTTP {statusCode}).";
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
