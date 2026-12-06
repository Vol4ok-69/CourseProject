using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NetScope.Cli.Api.Http;

public sealed class ApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;

    private readonly string? _accessToken;

    public ApiClient(HttpClient httpClient, string? accessToken = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);

        if (accessToken is not null && string.IsNullOrWhiteSpace(accessToken))
        {
            throw new ArgumentException("Токен доступа не может быть пустым.", nameof(accessToken));
        }

        _httpClient = httpClient;
        _accessToken = accessToken;
    }

    public async Task<ApiResponse<TResponse>> SendAsync<TResponse>(
        HttpMethod method,
        string requestUri,
        HttpContent? content = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(method);
        ArgumentException.ThrowIfNullOrWhiteSpace(requestUri);

        using var request = new HttpRequestMessage(method, requestUri)
        {
            Content = content
        };

        if (_accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
        }

        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        var responseContent = response.Content is null
            ? string.Empty
            : await response.Content.ReadAsStringAsync(cancellationToken);

        var responseContentType = response.Content?.Headers.ContentType;

        if (!response.IsSuccessStatusCode)
        {
            var error = CreateApiError(response, responseContent, responseContentType);
            return ApiResponse<TResponse>.Failure(error);
        }

        var location = response.Headers.Location?.ToString();

        if (response.StatusCode == HttpStatusCode.NoContent || string.IsNullOrWhiteSpace(responseContent))
        {
            return ApiResponse<TResponse>.Success(response.StatusCode, default, location);
        }

        if (typeof(TResponse) == typeof(string))
        {
            return ApiResponse<TResponse>.Success(response.StatusCode, (TResponse)(object)responseContent, location);
        }

        if (!IsJsonContent(responseContentType))
        {
            return ApiResponse<TResponse>.Failure(new ApiError
            {
                StatusCode = response.StatusCode,
                Code = "UNSUPPORTED_CONTENT_TYPE"
            });
        }

        var data = JsonSerializer.Deserialize<TResponse>(responseContent, JsonOptions);

        return ApiResponse<TResponse>.Success(response.StatusCode, data, location);
    }

    private static ApiError CreateApiError(HttpResponseMessage response, string responseContent, MediaTypeHeaderValue? contentType)
    {
        var error = new ApiError
        {
            StatusCode = response.StatusCode,
            RetryAfter = response.Headers.RetryAfter?.ToString(),
            RawContent = string.IsNullOrWhiteSpace(responseContent)
                ? null
                : responseContent
        };

        if (string.IsNullOrWhiteSpace(responseContent) || !IsJsonContent(contentType))
        {
            return new ApiError
            {
                StatusCode = response.StatusCode,
                Title = response.ReasonPhrase,
                RetryAfter = error.RetryAfter,
                RawContent = error.RawContent
            };
        }

        try
        {
            var problem = JsonSerializer.Deserialize<ProblemDetailsPayload>(responseContent, JsonOptions);

            if (problem is null)
            {
                return error;
            }

            return new ApiError
            {
                StatusCode = response.StatusCode,
                Type = problem.Type,
                Title = problem.Title ?? response.ReasonPhrase,
                Detail = problem.Detail,
                Instance = problem.Instance,
                Code = problem.Code,
                TraceId = problem.TraceId,
                Errors = problem.Errors,
                RetryAfter = error.RetryAfter,
                RawContent = error.RawContent
            };
        }
        catch (JsonException)
        {
            return new ApiError
            {
                StatusCode = response.StatusCode,
                Title = response.ReasonPhrase,
                RetryAfter = error.RetryAfter,
                RawContent = error.RawContent
            };
        }
    }

    private static bool IsJsonContent(MediaTypeHeaderValue? contentType)
    {
        var mediaType = contentType?.MediaType;

        return mediaType is not null &&
            (mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
                mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class ProblemDetailsPayload
    {
        [JsonPropertyName("type")]
        public string? Type { get; init; }

        [JsonPropertyName("title")]
        public string? Title { get; init; }

        [JsonPropertyName("detail")]
        public string? Detail { get; init; }

        [JsonPropertyName("instance")]
        public string? Instance { get; init; }

        [JsonPropertyName("code")]
        public string? Code { get; init; }

        [JsonPropertyName("traceId")]
        public string? TraceId { get; init; }

        [JsonPropertyName("errors")]
        public Dictionary<string, string[]>? Errors { get; init; }
    }
}
