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
        if (!string.IsNullOrWhiteSpace(Detail))
        {
            return Detail;
        }

        if (!string.IsNullOrWhiteSpace(Title))
        {
            return Title;
        }

        return $"API request failed with HTTP {(int)StatusCode}.";
    }
}
