using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using NetScope.Bot.Api.Contracts;
using NetScope.Bot.Configuration;

namespace NetScope.Bot.Api;

/// <summary>
/// Контракт HTTP-клиента служебного API Backend NetScope для Bot.
/// </summary>
public interface INetScopeBackendClient
{
    Task<BackendApiResult<BotAccountStatusDto>> RedeemLinkTokenAsync(
        RedeemBotLinkTokenDto request,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult> UnlinkAccountAsync(
        long botUserId,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult<ProjectDtoPagedResultDto>> GetProjectsAsync(
        long botUserId,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult<ProjectDto>> GetProjectAsync(
        long botUserId,
        string projectSelector,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult<AnalysisSummaryDtoPagedResultDto>> GetProjectAnalysesAsync(
        long botUserId,
        string projectSelector,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult<AnalysisDto>> GetLatestProjectAnalysisAsync(
        long botUserId,
        string projectSelector,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult<AnalysisDto>> GetProjectAnalysisByIdAsync(
        long botUserId,
        string projectSelector,
        int analysisId,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult<AnalysisComparisonDto>> CompareProjectAnalysesAsync(
        long botUserId,
        string projectSelector,
        int? baseAnalysisId = null,
        int? targetAnalysisId = null,
        string? baseCommit = null,
        string? targetCommit = null,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult<AnalysisDto>> StartProjectAnalysisAsync(
        long botUserId,
        string projectSelector,
        CreateProjectAnalysisDto request,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult<DashboardOverviewDto>> GetDashboardOverviewAsync(
        long botUserId,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult<BotAccountStatusDto>> GetAccountStatusAsync(
        long botUserId,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult<BotAccountStatusDto>> UpdateNotificationsAsync(
        long botUserId,
        bool isEnabled,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult<GitHubSyncResultDto>> SyncProjectAsync(
        long botUserId,
        string projectSelector,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult<ClaimBotNotificationsResponseDto>> ClaimNotificationsAsync(
        int batchSize,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult> AckNotificationAsync(
        int notificationId,
        Guid claimToken,
        CancellationToken cancellationToken = default);

    Task<BackendApiResult> RetryNotificationAsync(
        int notificationId,
        Guid claimToken,
        string? error,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Типизированный HTTP-клиент интеграционных и Outbox маршрутов Backend NetScope.
/// Использует сгенерированные через NSwag DTO и сервисную аутентификацию X-NetScope-Bot-Key.
/// </summary>
public sealed class NetScopeBackendClient : INetScopeBackendClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _httpClient;
    private readonly ILogger<NetScopeBackendClient> _logger;

    public NetScopeBackendClient(HttpClient httpClient, ILogger<NetScopeBackendClient> logger)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<BackendApiResult<BotAccountStatusDto>> RedeemLinkTokenAsync(
        RedeemBotLinkTokenDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SendForJsonAsync<BotAccountStatusDto>(
            HttpMethod.Post,
            "api/integrations/bot/link",
            request,
            botUserId: null,
            cancellationToken);
    }

    public Task<BackendApiResult> UnlinkAccountAsync(
        long botUserId,
        CancellationToken cancellationToken = default)
    {
        return SendForNoContentAsync(
            HttpMethod.Delete,
            "api/integrations/bot/link",
            body: null,
            botUserId,
            cancellationToken);
    }

    public Task<BackendApiResult<ProjectDtoPagedResultDto>> GetProjectsAsync(
        long botUserId,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        return SendForJsonAsync<ProjectDtoPagedResultDto>(
            HttpMethod.Get,
            $"api/integrations/bot/projects?page={page}&pageSize={pageSize}",
            body: null,
            botUserId,
            cancellationToken);
    }

    public Task<BackendApiResult<ProjectDto>> GetProjectAsync(
        long botUserId,
        string projectSelector,
        CancellationToken cancellationToken = default)
    {
        var encoded = SelectorPath.Encode(projectSelector);
        return SendForJsonAsync<ProjectDto>(
            HttpMethod.Get,
            $"api/integrations/bot/projects/{encoded}",
            body: null,
            botUserId,
            cancellationToken);
    }

    public Task<BackendApiResult<AnalysisSummaryDtoPagedResultDto>> GetProjectAnalysesAsync(
        long botUserId,
        string projectSelector,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var encoded = SelectorPath.Encode(projectSelector);
        return SendForJsonAsync<AnalysisSummaryDtoPagedResultDto>(
            HttpMethod.Get,
            $"api/integrations/bot/projects/{encoded}/analyses?page={page}&pageSize={pageSize}",
            body: null,
            botUserId,
            cancellationToken);
    }

    public Task<BackendApiResult<AnalysisDto>> GetLatestProjectAnalysisAsync(
        long botUserId,
        string projectSelector,
        CancellationToken cancellationToken = default)
    {
        var encoded = SelectorPath.Encode(projectSelector);
        return SendForJsonAsync<AnalysisDto>(
            HttpMethod.Get,
            $"api/integrations/bot/projects/{encoded}/analyses/latest",
            body: null,
            botUserId,
            cancellationToken);
    }

    public Task<BackendApiResult<AnalysisDto>> GetProjectAnalysisByIdAsync(
        long botUserId,
        string projectSelector,
        int analysisId,
        CancellationToken cancellationToken = default)
    {
        var encoded = SelectorPath.Encode(projectSelector);
        return SendForJsonAsync<AnalysisDto>(
            HttpMethod.Get,
            $"api/integrations/bot/projects/{encoded}/analyses/{analysisId}",
            body: null,
            botUserId,
            cancellationToken);
    }

    public Task<BackendApiResult<AnalysisComparisonDto>> CompareProjectAnalysesAsync(
        long botUserId,
        string projectSelector,
        int? baseAnalysisId = null,
        int? targetAnalysisId = null,
        string? baseCommit = null,
        string? targetCommit = null,
        CancellationToken cancellationToken = default)
    {
        var encoded = SelectorPath.Encode(projectSelector);
        var queryParts = new List<string>(2);

        if (baseAnalysisId.HasValue)
        {
            queryParts.Add($"baseAnalysisId={baseAnalysisId.Value}");
        }

        if (targetAnalysisId.HasValue)
        {
            queryParts.Add($"targetAnalysisId={targetAnalysisId.Value}");
        }

        if (!string.IsNullOrWhiteSpace(baseCommit))
        {
            queryParts.Add($"baseCommit={Uri.EscapeDataString(baseCommit.Trim())}");
        }

        if (!string.IsNullOrWhiteSpace(targetCommit))
        {
            queryParts.Add($"targetCommit={Uri.EscapeDataString(targetCommit.Trim())}");
        }

        var query = queryParts.Count > 0 ? "?" + string.Join("&", queryParts) : string.Empty;
        return SendForJsonAsync<AnalysisComparisonDto>(
            HttpMethod.Get,
            $"api/integrations/bot/projects/{encoded}/analyses/compare{query}",
            body: null,
            botUserId,
            cancellationToken);
    }

    public Task<BackendApiResult<AnalysisDto>> StartProjectAnalysisAsync(
        long botUserId,
        string projectSelector,
        CreateProjectAnalysisDto request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var encoded = SelectorPath.Encode(projectSelector);
        return SendForJsonAsync<AnalysisDto>(
            HttpMethod.Post,
            $"api/integrations/bot/projects/{encoded}/analyses",
            request,
            botUserId,
            cancellationToken);
    }

    public Task<BackendApiResult<DashboardOverviewDto>> GetDashboardOverviewAsync(
        long botUserId,
        CancellationToken cancellationToken = default)
    {
        return SendForJsonAsync<DashboardOverviewDto>(
            HttpMethod.Get,
            "api/integrations/bot/dashboard/overview",
            body: null,
            botUserId,
            cancellationToken);
    }

    public Task<BackendApiResult<BotAccountStatusDto>> GetAccountStatusAsync(
        long botUserId,
        CancellationToken cancellationToken = default)
    {
        return SendForJsonAsync<BotAccountStatusDto>(
            HttpMethod.Get,
            "api/integrations/bot/account",
            body: null,
            botUserId,
            cancellationToken);
    }

    public Task<BackendApiResult<BotAccountStatusDto>> UpdateNotificationsAsync(
        long botUserId,
        bool isEnabled,
        CancellationToken cancellationToken = default)
    {
        var payload = new UpdateBotNotificationsDto { IsEnabled = isEnabled };
        return SendForJsonAsync<BotAccountStatusDto>(
            HttpMethod.Put,
            "api/integrations/bot/account/notifications",
            payload,
            botUserId,
            cancellationToken);
    }

    public Task<BackendApiResult<GitHubSyncResultDto>> SyncProjectAsync(
        long botUserId,
        string projectSelector,
        CancellationToken cancellationToken = default)
    {
        var encoded = SelectorPath.Encode(projectSelector);
        return SendForJsonAsync<GitHubSyncResultDto>(
            HttpMethod.Post,
            $"api/integrations/bot/projects/{encoded}/sync",
            body: null,
            botUserId,
            cancellationToken);
    }

    public Task<BackendApiResult<ClaimBotNotificationsResponseDto>> ClaimNotificationsAsync(
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        var payload = new ClaimBotNotificationsDto { BatchSize = batchSize };
        return SendForJsonAsync<ClaimBotNotificationsResponseDto>(
            HttpMethod.Post,
            "api/integrations/bot/notifications/claim",
            payload,
            botUserId: null,
            cancellationToken);
    }

    public Task<BackendApiResult> AckNotificationAsync(
        int notificationId,
        Guid claimToken,
        CancellationToken cancellationToken = default)
    {
        var payload = new AckBotNotificationDto { ClaimToken = claimToken };
        return SendForNoContentAsync(
            HttpMethod.Post,
            $"api/integrations/bot/notifications/{notificationId}/ack",
            payload,
            botUserId: null,
            cancellationToken);
    }

    public Task<BackendApiResult> RetryNotificationAsync(
        int notificationId,
        Guid claimToken,
        string? error,
        CancellationToken cancellationToken = default)
    {
        var payload = new RetryBotNotificationDto
        {
            ClaimToken = claimToken,
            Error = error
        };

        return SendForNoContentAsync(
            HttpMethod.Post,
            $"api/integrations/bot/notifications/{notificationId}/retry",
            payload,
            botUserId: null,
            cancellationToken);
    }

    private async Task<BackendApiResult<T>> SendForJsonAsync<T>(
        HttpMethod method,
        string relativePath,
        object? body,
        long? botUserId,
        CancellationToken cancellationToken)
    {
        using var request = CreateRequest(method, relativePath, body, botUserId);

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var error = await ReadProblemDetailsAsync(response, cancellationToken);
                return BackendApiResult<T>.Failure(error);
            }

            var value = await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
            if (value is null)
            {
                return BackendApiResult<T>.Failure(new BackendApiError(
                    response.StatusCode,
                    "EMPTY_RESPONSE",
                    "Backend вернул пустой ответ."));
            }

            return BackendApiResult<T>.Success(value);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Таймаут запроса к Backend API: {Method} {Path}", method, relativePath);
            return BackendApiResult<T>.Failure(new BackendApiError(
                HttpStatusCode.RequestTimeout,
                "REQUEST_TIMEOUT",
                "Превышено время ожидания ответа от Backend.",
                IsNetworkError: true));
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("Сетевая ошибка при обращении к Backend API ({Method} {Path}): {Message}", method, relativePath, ex.Message);
            return BackendApiResult<T>.Failure(new BackendApiError(
                HttpStatusCode.ServiceUnavailable,
                "BACKEND_UNAVAILABLE",
                "Сервис NetScope временно недоступен.",
                IsNetworkError: true));
        }
        catch (JsonException)
        {
            _logger.LogWarning("Не удалось разобрать JSON-ответ от Backend API: {Method} {Path}", method, relativePath);
            return BackendApiResult<T>.Failure(new BackendApiError(
                HttpStatusCode.BadGateway,
                "INVALID_RESPONSE",
                "Не удалось обработать ответ Backend."));
        }
    }

    private async Task<BackendApiResult> SendForNoContentAsync(
        HttpMethod method,
        string relativePath,
        object? body = null,
        long? botUserId = null,
        CancellationToken cancellationToken = default)
    {
        using var request = CreateRequest(method, relativePath, body, botUserId);

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var error = await ReadProblemDetailsAsync(response, cancellationToken);
                return BackendApiResult.Failure(error);
            }

            return BackendApiResult.Success();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Таймаут запроса к Backend API: {Method} {Path}", method, relativePath);
            return BackendApiResult.Failure(new BackendApiError(
                HttpStatusCode.RequestTimeout,
                "REQUEST_TIMEOUT",
                "Превышено время ожидания ответа от Backend.",
                IsNetworkError: true));
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("Сетевая ошибка при обращении к Backend API ({Method} {Path}): {Message}", method, relativePath, ex.Message);
            return BackendApiResult.Failure(new BackendApiError(
                HttpStatusCode.ServiceUnavailable,
                "BACKEND_UNAVAILABLE",
                "Сервис NetScope временно недоступен.",
                IsNetworkError: true));
        }
    }

    private static HttpRequestMessage CreateRequest(
        HttpMethod method,
        string relativePath,
        object? body,
        long? botUserId)
    {
        var request = new HttpRequestMessage(method, relativePath);

        if (botUserId.HasValue)
        {
            request.Headers.Add(BotClientOptions.BotUserIdHeaderName, botUserId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: JsonOptions);
        }

        return request;
    }

    private static async Task<BackendApiError> ReadProblemDetailsAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            var raw = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                using var doc = JsonDocument.Parse(raw);
                var root = doc.RootElement;

                var code = root.TryGetProperty("code", out var codeProp) && codeProp.ValueKind == JsonValueKind.String
                    ? codeProp.GetString()
                    : null;

                var detail = root.TryGetProperty("detail", out var detailProp) && detailProp.ValueKind == JsonValueKind.String
                    ? detailProp.GetString()
                    : null;

                var title = root.TryGetProperty("title", out var titleProp) && titleProp.ValueKind == JsonValueKind.String
                    ? titleProp.GetString()
                    : null;

                var message = !string.IsNullOrWhiteSpace(detail)
                    ? detail
                    : !string.IsNullOrWhiteSpace(title)
                        ? title
                        : $"Backend вернул ошибку HTTP {(int)response.StatusCode}.";

                return new BackendApiError(response.StatusCode, code, message);
            }
        }
        catch
        {
            // Игнорируем некорректный формат тела ошибки, возвращая безопасное сообщение.
        }

        return new BackendApiError(
            response.StatusCode,
            null,
            $"Backend вернул ошибку HTTP {(int)response.StatusCode}.");
    }
}
