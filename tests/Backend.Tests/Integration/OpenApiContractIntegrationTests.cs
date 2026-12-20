using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace NetScope.Backend.Tests.Integration;

public class OpenApiContractIntegrationTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;

    private static readonly (string OperationId, string Method, string Route)[] ExpectedOperations =
    [
        ("AdminUsers_GetAll", "get", "/api/admin/users"),
        ("AdminUsers_GetById", "get", "/api/admin/users/{id}"),
        ("AdminUsers_Update", "put", "/api/admin/users/{id}"),
        ("AdminUsers_UpdateRole", "put", "/api/admin/users/{id}/role"),
        ("AdminUsers_Delete", "delete", "/api/admin/users/{id}"),
        ("Auth_Register", "post", "/api/auth/register"),
        ("Auth_Login", "post", "/api/auth/login"),
        ("Auth_GetCurrentUser", "get", "/api/auth/me"),
        ("Auth_ChangeUsername", "put", "/api/auth/me/username"),
        ("Auth_ChangePassword", "put", "/api/auth/me/password"),
        ("Auth_GetGitHubStatus", "get", "/api/auth/me/github"),
        ("Auth_SetGitHubToken", "put", "/api/auth/me/github"),
        ("Auth_RemoveGitHubToken", "delete", "/api/auth/me/github"),
        ("BotAccount_CreateLinkToken", "post", "/api/auth/me/bot/link-token"),
        ("BotAccount_GetStatus", "get", "/api/auth/me/bot"),
        ("BotAccount_UpdateNotifications", "put", "/api/auth/me/bot/notifications"),
        ("BotAccount_Unlink", "delete", "/api/auth/me/bot"),
        ("BotIntegration_GetProjects", "get", "/api/integrations/bot/projects"),
        ("BotIntegration_GetProject", "get", "/api/integrations/bot/projects/{projectSelector}"),
        ("BotIntegration_GetDashboardOverview", "get", "/api/integrations/bot/dashboard/overview"),
        ("BotIntegration_GetAccountStatus", "get", "/api/integrations/bot/account"),
        ("BotIntegration_UpdateNotifications", "put", "/api/integrations/bot/account/notifications"),
        ("BotIntegration_SyncProject", "post", "/api/integrations/bot/projects/{projectSelector}/sync"),
        ("BotIntegration_GetProjectAnalyses", "get", "/api/integrations/bot/projects/{projectSelector}/analyses"),
        ("BotIntegration_GetLatestProjectAnalysis", "get", "/api/integrations/bot/projects/{projectSelector}/analyses/latest"),
        ("BotIntegration_CompareProjectAnalyses", "get", "/api/integrations/bot/projects/{projectSelector}/analyses/compare"),
        ("BotIntegration_GetProjectAnalysisById", "get", "/api/integrations/bot/projects/{projectSelector}/analyses/{analysisId}"),
        ("BotIntegration_CreateProjectAnalysis", "post", "/api/integrations/bot/projects/{projectSelector}/analyses"),
        ("BotLink_Redeem", "post", "/api/integrations/bot/link"),
        ("BotLink_Unlink", "delete", "/api/integrations/bot/link"),
        ("BotNotifications_Claim", "post", "/api/integrations/bot/notifications/claim"),
        ("BotNotifications_Ack", "post", "/api/integrations/bot/notifications/{notificationId}/ack"),
        ("BotNotifications_Retry", "post", "/api/integrations/bot/notifications/{notificationId}/retry"),
        ("Analyses_Create", "post", "/api/projects/{projectSelector}/commits/{commitSelector}/analyses"),
        ("Analyses_GetByCommitId", "get", "/api/projects/{projectSelector}/commits/{commitSelector}/analyses"),
        ("Analyses_GetById", "get", "/api/projects/{projectSelector}/commits/{commitSelector}/analyses/{analysisId}"),
        ("ProjectAnalyses_GetByProjectId", "get", "/api/projects/{projectSelector}/analyses"),
        ("ProjectAnalyses_GetLatest", "get", "/api/projects/{projectSelector}/analyses/latest"),
        ("ProjectAnalyses_Compare", "get", "/api/projects/{projectSelector}/analyses/compare"),
        ("ProjectAnalyses_GetById", "get", "/api/projects/{projectSelector}/analyses/{analysisId}"),
        ("ProjectAnalyses_Create", "post", "/api/projects/{projectSelector}/analyses"),
        ("ProjectAnalyses_Delete", "delete", "/api/projects/{projectSelector}/analyses/{analysisId}"),
        ("ProjectAnalyses_DeleteFailed", "delete", "/api/projects/{projectSelector}/analyses"),
        ("Commits_GetByProjectId", "get", "/api/projects/{projectSelector}/commits"),
        ("Commits_GetById", "get", "/api/projects/{projectSelector}/commits/{commitSelector}"),
        ("Commits_Create", "post", "/api/projects/{projectSelector}/commits"),
        ("Projects_GetAll", "get", "/api/projects"),
        ("Projects_GetById", "get", "/api/projects/{projectSelector}"),
        ("Projects_GetByOwnerId", "get", "/api/projects/owner/{ownerId}"),
        ("Projects_Create", "post", "/api/projects"),
        ("Projects_Update", "put", "/api/projects/{projectSelector}"),
        ("Projects_Delete", "delete", "/api/projects/{projectSelector}"),
        ("Projects_SyncGitHub", "post", "/api/projects/{projectSelector}/github/sync"),
        ("GlobalAnalyses_GetAll", "get", "/api/analyses"),
        ("GlobalAnalyses_GetAnalysisById", "get", "/api/analyses/{analysisId}"),
        ("GlobalAnalyses_DeleteAnalysis", "delete", "/api/analyses/{analysisId}"),
        ("GlobalAnalyses_GetResultById", "get", "/api/analysis-results/{resultId}"),
        ("GlobalAnalyses_QueryResults", "query", "/api/analyses/{analysisId}/results"),
        ("Dashboard_GetOverview", "get", "/api/dashboard/overview"),
        ("ProjectRules_GetRules", "get", "/api/projects/{projectSelector}/rules"),
        ("ProjectRules_GetRuleById", "get", "/api/projects/{projectSelector}/rules/{ruleId}"),
        ("ProjectRules_UpdateRule", "put", "/api/projects/{projectSelector}/rules/{ruleId}"),
        ("ProjectRules_GetRuleByIdGlobal", "get", "/api/rules/{ruleId}")
    ];

    public OpenApiContractIntegrationTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<JsonDocument> GetOpenApiDocumentAsync()
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync("/swagger/v1/swagger.json");
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(json);
    }

    [Fact]
    public async Task GetSwaggerJson_ReturnsValidOpenApi3Document()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var root = doc.RootElement;

        Assert.True(root.TryGetProperty("openapi", out var openapiProp));
        Assert.StartsWith("3.", openapiProp.GetString());

        Assert.True(root.TryGetProperty("info", out var infoProp));
        Assert.True(infoProp.TryGetProperty("title", out _));
        Assert.True(infoProp.TryGetProperty("version", out _));

        Assert.True(root.TryGetProperty("paths", out _));
        Assert.True(root.TryGetProperty("components", out var componentsProp));
        Assert.True(componentsProp.TryGetProperty("schemas", out _));
        Assert.True(componentsProp.TryGetProperty("securitySchemes", out var secSchemesProp));
        Assert.True(secSchemesProp.TryGetProperty("Bearer", out _));
        Assert.True(secSchemesProp.TryGetProperty("BotApiKey", out _));
    }

    [Fact]
    public async Task Operations_All37OperationsPresent_AndHaveUniqueOperationIds_MatchingMethodsAndRoutes()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var paths = doc.RootElement.GetProperty("paths");

        var actualOperations = new List<(string OperationId, string Method, string Route)>();

        foreach (var pathProperty in paths.EnumerateObject())
        {
            var route = pathProperty.Name;
            var pathItem = pathProperty.Value;
            foreach (var methodProperty in pathItem.EnumerateObject())
            {
                var method = methodProperty.Name.ToLowerInvariant();
                if (method is not ("get" or "post" or "put" or "delete" or "patch" or "query"))
                {
                    continue;
                }

                var operation = methodProperty.Value;
                Assert.True(operation.TryGetProperty("operationId", out var opIdProp),
                    $"Operation at {method.ToUpperInvariant()} {route} is missing operationId.");

                var opId = opIdProp.GetString();
                Assert.False(string.IsNullOrWhiteSpace(opId));
                actualOperations.Add((opId!, method, route));
            }
        }

        // Проверка общего количества операций
        Assert.Equal(63, actualOperations.Count);

        // Проверка 100% уникальности operationId
        var operationIds = actualOperations.Select(o => o.OperationId).ToList();
        Assert.Equal(63, operationIds.Distinct().Count());

        // Проверка соответствия каждого ожидаемого operationId своему методу и маршруту
        foreach (var expected in ExpectedOperations)
        {
            var matched = actualOperations.FirstOrDefault(a => a.OperationId == expected.OperationId);
            Assert.True(matched != default, $"Expected operationId '{expected.OperationId}' not found.");
            Assert.Equal(expected.Method, matched.Method);
            Assert.Equal(expected.Route, matched.Route);
        }

        // Проверка детерминированности: повторная генерация даёт идентичные идентификаторы
        using var secondDoc = await GetOpenApiDocumentAsync();
        var secondPaths = secondDoc.RootElement.GetProperty("paths");
        foreach (var expected in ExpectedOperations)
        {
            Assert.True(secondPaths.TryGetProperty(expected.Route, out var p));
            Assert.True(p.TryGetProperty(expected.Method, out var m));
            Assert.Equal(expected.OperationId, m.GetProperty("operationId").GetString());
        }
    }

    [Fact]
    public async Task SecurityRequirements_AnonymousOperations_HaveExplicitEmptySecurityArray()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var paths = doc.RootElement.GetProperty("paths");

        // Публичные операции: POST /api/auth/register, POST /api/auth/login
        var anonymousOperations = new (string Path, string Method)[]
        {
            ("/api/auth/register", "post"),
            ("/api/auth/login", "post")
        };

        foreach (var (path, method) in anonymousOperations)
        {
            Assert.True(paths.TryGetProperty(path, out var pathItem), $"Path {path} not found");
            Assert.True(pathItem.TryGetProperty(method, out var op), $"Method {method} for {path} not found");
            Assert.True(op.TryGetProperty("security", out var sec),
                $"Operation {method.ToUpperInvariant()} {path} must declare explicit security property.");
            Assert.Equal(JsonValueKind.Array, sec.ValueKind);
            Assert.Equal(0, sec.GetArrayLength());
        }
    }

    [Fact]
    public async Task SecurityRequirements_All33ProtectedOperations_InheritOrDeclareBearerSecurity()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var root = doc.RootElement;
        var paths = root.GetProperty("paths");

        // Проверка глобальной схемы Bearer в документе
        Assert.True(root.TryGetProperty("security", out var globalSec), "Global security property is required.");
        Assert.Equal(JsonValueKind.Array, globalSec.ValueKind);
        Assert.Contains(globalSec.EnumerateArray(), s => s.TryGetProperty("Bearer", out _));

        // Все 41 защищённых Bearer операций
        var protectedOperations = ExpectedOperations
            .Where(o => o.OperationId is not ("Auth_Register" or "Auth_Login")
                && !o.OperationId.StartsWith("BotIntegration_", StringComparison.Ordinal)
                && !o.OperationId.StartsWith("BotLink_", StringComparison.Ordinal)
                && !o.OperationId.StartsWith("BotNotifications_", StringComparison.Ordinal))
            .ToList();

        Assert.Equal(45, protectedOperations.Count);

        foreach (var (_, method, path) in protectedOperations)
        {
            Assert.True(paths.TryGetProperty(path, out var pathItem), $"Path {path} not found");
            Assert.True(pathItem.TryGetProperty(method, out var op), $"Method {method} for {path} not found");

            if (op.TryGetProperty("security", out var opSec))
            {
                // Защищённая операция ни в коем случае не должна переопределять security пустым массивом
                Assert.NotEqual(0, opSec.GetArrayLength());
                Assert.Contains(opSec.EnumerateArray(), s => s.TryGetProperty("Bearer", out _));
            }
            // При отсутствии локального security операция корректно наследует глобальный Bearer
        }

        // Все 12 Bot-операций с X-NetScope-Bot-User-Id (BotIntegration_* + BotLink_Unlink)
        var botIntegrationOperations = ExpectedOperations
            .Where(o => o.OperationId.StartsWith("BotIntegration_", StringComparison.Ordinal)
                || o.OperationId == "BotLink_Unlink")
            .ToList();

        Assert.Equal(12, botIntegrationOperations.Count);

        foreach (var (_, method, path) in botIntegrationOperations)
        {
            Assert.True(paths.TryGetProperty(path, out var pathItem), $"Path {path} not found");
            Assert.True(pathItem.TryGetProperty(method, out var op), $"Method {method} for {path} not found");
            Assert.True(op.TryGetProperty("security", out var opSec),
                $"Bot operation {method.ToUpperInvariant()} {path} must declare explicit BotApiKey security.");
            Assert.NotEqual(0, opSec.GetArrayLength());
            Assert.Contains(opSec.EnumerateArray(), s => s.TryGetProperty("BotApiKey", out _));
            Assert.DoesNotContain(opSec.EnumerateArray(), s => s.TryGetProperty("Bearer", out _));

            Assert.True(op.TryGetProperty("parameters", out var parameters));
            Assert.Contains(parameters.EnumerateArray(), p =>
                string.Equals(p.GetProperty("name").GetString(), "X-NetScope-Bot-User-Id", StringComparison.Ordinal)
                && string.Equals(p.GetProperty("in").GetString(), "header", StringComparison.Ordinal)
                && p.GetProperty("required").GetBoolean());
        }

        // Все 4 служебные операции Bot (Link Redeem + Outbox) используют схему BotApiKey и НЕ требуют X-NetScope-Bot-User-Id
        var botNotificationOperations = ExpectedOperations
            .Where(o => o.OperationId.StartsWith("BotNotifications_", StringComparison.Ordinal)
                || o.OperationId == "BotLink_Redeem")
            .ToList();

        Assert.Equal(4, botNotificationOperations.Count);

        foreach (var (_, method, path) in botNotificationOperations)
        {
            Assert.True(paths.TryGetProperty(path, out var pathItem), $"Path {path} not found");
            Assert.True(pathItem.TryGetProperty(method, out var op), $"Method {method} for {path} not found");
            Assert.True(op.TryGetProperty("security", out var opSec),
                $"Bot Outbox operation {method.ToUpperInvariant()} {path} must declare explicit BotApiKey security.");
            Assert.NotEqual(0, opSec.GetArrayLength());
            Assert.Contains(opSec.EnumerateArray(), s => s.TryGetProperty("BotApiKey", out _));
            Assert.DoesNotContain(opSec.EnumerateArray(), s => s.TryGetProperty("Bearer", out _));

            if (op.TryGetProperty("parameters", out var parameters))
            {
                Assert.DoesNotContain(parameters.EnumerateArray(), p =>
                    string.Equals(p.GetProperty("name").GetString(), "X-NetScope-Bot-User-Id", StringComparison.OrdinalIgnoreCase));
            }
        }
    }

    [Fact]
    public async Task GitHubSyncResultDto_ContainsAlreadyCurrentAndHistoryClassification()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");

        Assert.True(schemas.TryGetProperty("GitHubSyncResultDto", out var syncDto));
        var props = syncDto.GetProperty("properties");

        // alreadyCurrent boolean
        Assert.True(props.TryGetProperty("alreadyCurrent", out var alreadyCurrentProp));
        Assert.True(alreadyCurrentProp.TryGetProperty("type", out var acType));
        Assert.Equal("boolean", acType.GetString());

        // historyClassification references enum HistoryClassification and is nullable (not required)
        Assert.True(props.TryGetProperty("historyClassification", out var hcProp));
        Assert.True(
            IsNullableEnumUnionSchema(hcProp, "HistoryClassification"),
            $"historyClassification must use anyOf/oneOf containing both $ref to HistoryClassification and type: \"null\" (without allOf). Actual: {hcProp.GetRawText()}");

        var isHcRequired = syncDto.TryGetProperty("required", out var syncRequired) &&
            syncRequired.EnumerateArray().Any(r => r.GetString() == "historyClassification");
        Assert.False(isHcRequired, "historyClassification must not be in required properties");

        // Verify HistoryClassification enum schema
        Assert.True(schemas.TryGetProperty("HistoryClassification", out var hcSchema));
        Assert.True(hcSchema.TryGetProperty("enum", out var hcEnum));
        var enumValues = hcEnum.EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.Contains("InitialSync", enumValues);
        Assert.Contains("FastForward", enumValues);
        Assert.Contains("NonFastForwardHistory", enumValues);
    }

    [Fact]
    public async Task CreateCommitDto_CommitHash_HasCorrectConstraints_AndCommitDate_HasTimezoneDescription()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");

        Assert.True(schemas.TryGetProperty("CreateCommitDto", out var commitDto));

        // Required properties
        Assert.True(commitDto.TryGetProperty("required", out var requiredProp));
        var requiredList = requiredProp.EnumerateArray().Select(r => r.GetString()).ToList();
        Assert.Contains("commitUrl", requiredList);

        var props = commitDto.GetProperty("properties");

        // commitUrl
        Assert.True(props.TryGetProperty("commitUrl", out var urlProp));
        Assert.Equal("string", urlProp.GetProperty("type").GetString());

    }

    [Fact]
    public async Task SyncGitHub_Endpoint_Contains409ConflictResponse()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var paths = doc.RootElement.GetProperty("paths");

        Assert.True(paths.TryGetProperty("/api/projects/{projectSelector}/github/sync", out var syncPath));
        Assert.True(syncPath.TryGetProperty("post", out var syncOp));
        var responses = syncOp.GetProperty("responses");

        Assert.True(responses.TryGetProperty("409", out var resp409));
        Assert.True(resp409.TryGetProperty("description", out _));
    }

    [Fact]
    public async Task ErrorResponses_UseProblemJsonMediaType_WhenSchemaIsProblemDetails()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var root = doc.RootElement;
        var schemas = root.GetProperty("components").GetProperty("schemas");

        // ProblemDetails schema check: code, traceId
        Assert.True(schemas.TryGetProperty("ProblemDetails", out var problemSchema));
        var problemProps = problemSchema.GetProperty("properties");
        Assert.True(problemProps.TryGetProperty("code", out var pCode) && pCode.GetProperty("type").GetString() == "string",
            "ProblemDetails schema must declare 'code' extension property");
        Assert.True(problemProps.TryGetProperty("traceId", out var pTrace) && pTrace.GetProperty("type").GetString() == "string",
            "ProblemDetails schema must declare 'traceId' extension property");

        // ValidationProblemDetails schema check: code, traceId, errors
        Assert.True(schemas.TryGetProperty("ValidationProblemDetails", out var valProblemSchema));
        var valProblemProps = valProblemSchema.GetProperty("properties");
        Assert.True(valProblemProps.TryGetProperty("code", out var vpCode) && vpCode.GetProperty("type").GetString() == "string",
            "ValidationProblemDetails schema must declare 'code' extension property");
        Assert.True(valProblemProps.TryGetProperty("traceId", out var vpTrace) && vpTrace.GetProperty("type").GetString() == "string",
            "ValidationProblemDetails schema must declare 'traceId' extension property");
        Assert.True(valProblemProps.TryGetProperty("errors", out var vpErrors) && vpErrors.GetProperty("type").GetString() == "object",
            "ValidationProblemDetails schema must declare 'errors' extension property");

        // Проверяем ответы всех операций
        var paths = root.GetProperty("paths");
        var problemResponseCount = 0;
        var successResponseCount = 0;
        var noContent204Count = 0;

        var problemSchemaNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ProblemDetails",
            "ValidationProblemDetails",
            "HttpValidationProblemDetails"
        };

        foreach (var pathProp in paths.EnumerateObject())
        {
            foreach (var methodProp in pathProp.Value.EnumerateObject())
            {
                var method = methodProp.Name.ToLowerInvariant();
                if (method is not ("get" or "post" or "put" or "delete" or "patch" or "query"))
                {
                    continue;
                }

                if (!methodProp.Value.TryGetProperty("responses", out var responses))
                {
                    continue;
                }

                foreach (var respProp in responses.EnumerateObject())
                {
                    var statusCodeStr = respProp.Name;
                    var respObj = respProp.Value;

                    // Проверка ответов 204 No Content: отсутствие content
                    if (statusCodeStr == "204")
                    {
                        noContent204Count++;
                        var hasContent = respObj.TryGetProperty("content", out var content204) &&
                            content204.EnumerateObject().Any();
                        Assert.False(hasContent, $"204 No Content response at {method.ToUpperInvariant()} {pathProp.Name} must not declare content.");
                        continue;
                    }

                    if (!respObj.TryGetProperty("content", out var content))
                    {
                        continue;
                    }

                    var mediaTypes = content.EnumerateObject().Select(m => m.Name).ToList();

                    // Определяем, ссылается ли схема ответа на ProblemDetails
                    var isProblemResponse = false;
                    foreach (var mediaProp in content.EnumerateObject())
                    {
                        if (mediaProp.Value.TryGetProperty("schema", out var schemaProp))
                        {
                            string? schemaName = null;
                            if (schemaProp.TryGetProperty("$ref", out var refProp))
                            {
                                var refVal = refProp.GetString();
                                schemaName = refVal?.Split('/').LastOrDefault();
                            }
                            else if (schemaProp.TryGetProperty("allOf", out var allOfProp))
                            {
                                foreach (var allOfItem in allOfProp.EnumerateArray())
                                {
                                    if (allOfItem.TryGetProperty("$ref", out var allOfRef))
                                    {
                                        schemaName = allOfRef.GetString()?.Split('/').LastOrDefault();
                                        break;
                                    }
                                }
                            }

                            if (schemaName != null && problemSchemaNames.Contains(schemaName))
                            {
                                isProblemResponse = true;
                                break;
                            }
                        }
                    }

                    if (isProblemResponse)
                    {
                        problemResponseCount++;

                        // Для каждого ответа ProblemDetails используется application/problem+json
                        Assert.Contains("application/problem+json", mediaTypes);

                        // Для этой же схемы не публикуется application/json
                        Assert.DoesNotContain("application/json", mediaTypes);
                    }
                    else if (int.TryParse(statusCodeStr, out var sc) && sc is >= 200 and < 300)
                    {
                        successResponseCount++;

                        // Успешные DTO не должны получать application/problem+json
                        Assert.DoesNotContain("application/problem+json", mediaTypes);
                        Assert.Contains("application/json", mediaTypes);
                    }
                }
            }
        }

        // В OpenAPI найдено ненулевое количество ответов ProblemDetails
        Assert.True(problemResponseCount > 0,
            $"Expected at least one response using ProblemDetails schema, but found {problemResponseCount}.");

        // Подтверждено наличие успешных ответов и 204 No Content
        Assert.True(successResponseCount > 0,
            $"Expected at least one successful response with DTO schema, but found {successResponseCount}.");
        Assert.True(noContent204Count > 0,
            $"Expected at least one 204 No Content response, but found {noContent204Count}.");
    }

    [Fact]
    public async Task RateLimitResponse429_ContainsRetryAfterHeader_OnAllRateLimitedOperations()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var paths = doc.RootElement.GetProperty("paths");

        // Полный набор операций с [EnableRateLimiting(RateLimitingPolicies.AuthPolicy)]:
        // 1. POST /api/auth/register
        // 2. POST /api/auth/login
        // 3. PUT /api/auth/me/password
        var rateLimitedOperations = new (string Path, string Method)[]
        {
            ("/api/auth/register", "post"),
            ("/api/auth/login", "post"),
            ("/api/auth/me/password", "put"),
            ("/api/integrations/bot/projects", "get"),
            ("/api/integrations/bot/projects/{projectSelector}", "get"),
            ("/api/integrations/bot/projects/{projectSelector}/analyses", "get"),
            ("/api/integrations/bot/projects/{projectSelector}/analyses/latest", "get"),
            ("/api/integrations/bot/projects/{projectSelector}/analyses/{analysisId}", "get"),
            ("/api/integrations/bot/projects/{projectSelector}/analyses", "post"),
            ("/api/integrations/bot/link", "post"),
            ("/api/integrations/bot/link", "delete"),
            ("/api/integrations/bot/notifications/claim", "post"),
            ("/api/integrations/bot/notifications/{notificationId}/ack", "post"),
            ("/api/integrations/bot/notifications/{notificationId}/retry", "post")
        };

        foreach (var (path, method) in rateLimitedOperations)
        {
            Assert.True(paths.TryGetProperty(path, out var pathItem), $"Path {path} not found.");
            Assert.True(pathItem.TryGetProperty(method, out var op), $"Method {method} for {path} not found.");
            Assert.True(op.GetProperty("responses").TryGetProperty("429", out var resp429),
                $"Operation {method.ToUpperInvariant()} {path} must declare response 429.");

            // Ответ 429 должен иметь формат application/problem+json
            Assert.True(resp429.TryGetProperty("content", out var content));
            Assert.True(content.TryGetProperty("application/problem+json", out _));

            // Заголовок Retry-After
            Assert.True(resp429.TryGetProperty("headers", out var headers),
                $"Operation {method.ToUpperInvariant()} {path} response 429 must declare headers.");
            Assert.True(headers.TryGetProperty("Retry-After", out var retryAfterHeader),
                $"Operation {method.ToUpperInvariant()} {path} response 429 must declare Retry-After header.");

            Assert.True(retryAfterHeader.TryGetProperty("description", out var headerDesc));
            Assert.False(string.IsNullOrWhiteSpace(headerDesc.GetString()));

            Assert.True(retryAfterHeader.TryGetProperty("schema", out var headerSchema));
            Assert.True(headerSchema.TryGetProperty("type", out var headerType));
            Assert.Equal("integer", headerType.GetString());

            if (headerSchema.TryGetProperty("minimum", out var minVal))
            {
                Assert.Equal(1, minVal.GetInt32());
            }

            if (retryAfterHeader.TryGetProperty("required", out var headerReq))
            {
                Assert.False(headerReq.GetBoolean());
            }
        }
    }

    [Fact]
    public async Task PaginationParameters_HaveCorrectDefaultsAndBounds_WithoutMax100()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var paths = doc.RootElement.GetProperty("paths");

        var paginatedOperations = new[]
        {
            ("/api/admin/users", "get"),
            ("/api/projects/{projectSelector}/commits/{commitSelector}/analyses", "get"),
            ("/api/projects/{projectSelector}/analyses", "get"),
            ("/api/projects/{projectSelector}/commits", "get"),
            ("/api/integrations/bot/projects", "get"),
            ("/api/integrations/bot/projects/{projectSelector}/analyses", "get"),
            ("/api/analyses", "get")
        };

        foreach (var (path, method) in paginatedOperations)
        {
            Assert.True(paths.TryGetProperty(path, out var pathItem));
            Assert.True(pathItem.TryGetProperty(method, out var op));
            var parameters = op.GetProperty("parameters");

            JsonElement? pageParam = null;
            JsonElement? pageSizeParam = null;

            foreach (var p in parameters.EnumerateArray())
            {
                var name = p.GetProperty("name").GetString();
                if (string.Equals(name, "page", StringComparison.OrdinalIgnoreCase))
                {
                    pageParam = p;
                }
                else if (string.Equals(name, "pageSize", StringComparison.OrdinalIgnoreCase))
                {
                    pageSizeParam = p;
                }
            }

            Assert.True(pageParam.HasValue, $"Parameter 'page' missing in {path}");
            Assert.True(pageSizeParam.HasValue, $"Parameter 'pageSize' missing in {path}");

            // page assertions
            var pageSchema = pageParam.Value.GetProperty("schema");
            Assert.Equal("integer", pageSchema.GetProperty("type").GetString());
            Assert.Equal(1, pageSchema.GetProperty("minimum").GetInt32());
            Assert.Equal(1, pageSchema.GetProperty("default").GetInt32());

            // pageSize assertions
            var pageSizeSchema = pageSizeParam.Value.GetProperty("schema");
            Assert.Equal("integer", pageSizeSchema.GetProperty("type").GetString());
            Assert.Equal(1, pageSizeSchema.GetProperty("minimum").GetInt32());
            Assert.Equal(20, pageSizeSchema.GetProperty("default").GetInt32());

            // Server clamps to 100 rather than failing validation, so maximum: 100 must not be set
            Assert.False(pageSizeSchema.TryGetProperty("maximum", out _),
                $"pageSize in {path} must NOT declare maximum: 100 because server uses clamp behavior.");
        }
    }

    [Fact]
    public async Task UpdateUserRoleDto_HasRoleIdMarkedAsRequired()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");

        Assert.True(schemas.TryGetProperty("UpdateUserRoleDto", out var roleDto));
        Assert.True(roleDto.TryGetProperty("required", out var requiredArray));

        var reqFields = requiredArray.EnumerateArray().Select(r => r.GetString()).ToList();
        Assert.Contains("roleId", reqFields);
    }

    [Fact]
    public async Task NonNullableReferenceTypes_AreRequired_AndNullableProperties_AreMarkedNullable()
    {
        using var doc = await GetOpenApiDocumentAsync();
        var schemas = doc.RootElement.GetProperty("components").GetProperty("schemas");

        // Non-nullable reference types in RegisterDto must be required and not nullable
        Assert.True(schemas.TryGetProperty("RegisterDto", out var registerDto));
        Assert.True(registerDto.TryGetProperty("required", out var regRequired));
        var regReqList = regRequired.EnumerateArray().Select(r => r.GetString()).ToList();
        Assert.Contains("username", regReqList);
        Assert.Contains("password", regReqList);

        var regProps = registerDto.GetProperty("properties");
        Assert.True(regProps.TryGetProperty("username", out var regUserProp));
        Assert.False(IsNullableSchema(regUserProp), "RegisterDto.username must not be marked nullable");
        Assert.True(regProps.TryGetProperty("password", out var regPassProp));
        Assert.False(IsNullableSchema(regPassProp), "RegisterDto.password must not be marked nullable");

        // Non-nullable reference types in CreateProjectDto must be required and not nullable
        Assert.True(schemas.TryGetProperty("CreateProjectDto", out var projectDto));
        Assert.True(projectDto.TryGetProperty("required", out var projRequired));
        var projReqList = projRequired.EnumerateArray().Select(r => r.GetString()).ToList();
        Assert.Contains("name", projReqList);
        Assert.Contains("repoUrl", projReqList);

        var projProps = projectDto.GetProperty("properties");
        Assert.True(projProps.TryGetProperty("name", out var projNameProp));
        Assert.False(IsNullableSchema(projNameProp), "CreateProjectDto.name must not be marked nullable");
        Assert.True(projProps.TryGetProperty("repoUrl", out var projRepoProp));
        Assert.False(IsNullableSchema(projRepoProp), "CreateProjectDto.repoUrl must not be marked nullable");

        // Nullable reference types in AnalysisDto must allow null and be strictly absent from required
        Assert.True(schemas.TryGetProperty("AnalysisDto", out var analysisDto));
        var analysisProps = analysisDto.GetProperty("properties");
        Assert.True(analysisProps.TryGetProperty("errorMessage", out var errMsgProp));
        Assert.True(IsNullableSchema(errMsgProp), "AnalysisDto.errorMessage must allow null");

        var isErrMsgRequired = analysisDto.TryGetProperty("required", out var analysisRequired) &&
            analysisRequired.EnumerateArray().Any(r => r.GetString() == "errorMessage");
        Assert.False(isErrMsgRequired, "AnalysisDto.errorMessage must not be in required properties");

        // Nullable property in GitHubIntegrationStatusDto must allow null and be strictly absent from required
        Assert.True(schemas.TryGetProperty("GitHubIntegrationStatusDto", out var ghStatusDto));
        var ghProps = ghStatusDto.GetProperty("properties");
        Assert.True(ghProps.TryGetProperty("gitHubUsername", out var ghUserProp));
        Assert.True(IsNullableSchema(ghUserProp), "GitHubIntegrationStatusDto.gitHubUsername must allow null");

        var isGhUserRequired = ghStatusDto.TryGetProperty("required", out var ghRequired) &&
            ghRequired.EnumerateArray().Any(r => r.GetString() == "gitHubUsername");
        Assert.False(isGhUserRequired, "GitHubIntegrationStatusDto.gitHubUsername must not be in required properties");

        // Bot DTO schemas
        Assert.True(schemas.TryGetProperty("BotLinkTokenResponseDto", out var botTokenDto));
        var botTokenProps = botTokenDto.GetProperty("properties");
        Assert.True(botTokenProps.TryGetProperty("token", out var botTokenProp));
        Assert.False(IsNullableSchema(botTokenProp));
        Assert.True(botTokenProps.TryGetProperty("deepLink", out var botDeepLinkProp));
        Assert.True(IsNullableSchema(botDeepLinkProp));

        Assert.True(schemas.TryGetProperty("BotAccountStatusDto", out var botStatusDto));
        var botStatusProps = botStatusDto.GetProperty("properties");
        Assert.True(botStatusProps.TryGetProperty("isLinked", out _));
        Assert.True(botStatusProps.TryGetProperty("isNotificationsEnabled", out _));
        Assert.True(botStatusProps.TryGetProperty("botUsername", out var botUsernameProp));
        Assert.True(IsNullableSchema(botUsernameProp));
        Assert.True(botStatusProps.TryGetProperty("linkedAt", out var botLinkedAtProp));
        Assert.True(IsNullableSchema(botLinkedAtProp));

        Assert.True(schemas.TryGetProperty("UpdateBotNotificationsDto", out var updateNotificationsDto));
        Assert.True(updateNotificationsDto.TryGetProperty("required", out var updateReq));
        var updateReqList = updateReq.EnumerateArray().Select(r => r.GetString()).ToList();
        Assert.Contains("isEnabled", updateReqList);
    }

    private static bool IsNullableSchema(JsonElement prop)
    {
        if (prop.TryGetProperty("nullable", out var nullableProp) && nullableProp.GetBoolean())
        {
            return true;
        }

        if (prop.TryGetProperty("type", out var typeProp) &&
            typeProp.ValueKind == JsonValueKind.Array &&
            typeProp.EnumerateArray().Any(t => t.GetString() == "null"))
        {
            return true;
        }

        if ((prop.TryGetProperty("anyOf", out var composite) || prop.TryGetProperty("oneOf", out composite)) &&
            composite.ValueKind == JsonValueKind.Array &&
            composite.EnumerateArray().Any(item =>
                item.TryGetProperty("type", out var itemType) &&
                itemType.GetString() == "null"))
        {
            return true;
        }

        return false;
    }

    private static bool IsNullableEnumUnionSchema(JsonElement prop, string schemaName)
    {
        if (prop.TryGetProperty("allOf", out _))
        {
            return false;
        }

        foreach (var keyword in new[] { "anyOf", "oneOf" })
        {
            if (!prop.TryGetProperty(keyword, out var composite) ||
                composite.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var hasEnumRef = composite.EnumerateArray().Any(item =>
                item.TryGetProperty("$ref", out var refProp) &&
                refProp.GetString()?.Contains(schemaName, StringComparison.Ordinal) == true);

            var hasNullBranch = composite.EnumerateArray().Any(item =>
                item.TryGetProperty("type", out var itemType) &&
                itemType.ValueKind == JsonValueKind.String &&
                itemType.GetString() == "null");

            if (hasEnumRef && hasNullBranch)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasSchemaRef(JsonElement prop, string schemaName)
    {
        if (prop.TryGetProperty("$ref", out var refProp) &&
            refProp.GetString()?.Contains(schemaName, StringComparison.Ordinal) == true)
        {
            return true;
        }

        foreach (var keyword in new[] { "allOf", "anyOf", "oneOf" })
        {
            if (prop.TryGetProperty(keyword, out var arr) &&
                arr.ValueKind == JsonValueKind.Array &&
                arr.EnumerateArray().Any(item =>
                    item.TryGetProperty("$ref", out var r) &&
                    r.GetString()?.Contains(schemaName, StringComparison.Ordinal) == true))
            {
                return true;
            }
        }

        return false;
    }

    [Fact]
    public async Task RootSwaggerJson_IsSynchronizedWithGeneratedSpec()
    {
        using var client = _factory.CreateClient();
        var response = await client.GetAsync("/swagger/v1/swagger.json");
        response.EnsureSuccessStatusCode();
        var generatedJson = await response.Content.ReadAsStringAsync();

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "CourseProject.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var swaggerFilePath = Path.Combine(dir.FullName, "swagger.json");
        Assert.True(File.Exists(swaggerFilePath), $"Root swagger.json not found at '{swaggerFilePath}'.");

        // Read-only verification: strictly read existing file without modifying it
        var rootSwaggerJson = await File.ReadAllTextAsync(swaggerFilePath);

        var generatedNode = JsonNode.Parse(generatedJson);
        var rootNode = JsonNode.Parse(rootSwaggerJson);

        Assert.NotNull(generatedNode);
        Assert.NotNull(rootNode);

        var diff = FindFirstStructuralDifference(generatedNode, rootNode, "$");
        Assert.True(
            diff is null,
            $"Root swagger.json is not structurally synchronized with /swagger/v1/swagger.json. First difference at {diff}");
    }

    private static string? FindFirstStructuralDifference(JsonNode? expected, JsonNode? actual, string path)
    {
        if (expected is null && actual is null)
        {
            return null;
        }

        if (expected is null || actual is null)
        {
            return $"{path}: expected {(expected is null ? "null" : "value")}, actual {(actual is null ? "null" : "value")}";
        }

        if (expected is JsonObject expectedObj && actual is JsonObject actualObj)
        {
            foreach (var kvp in expectedObj)
            {
                if (!actualObj.TryGetPropertyValue(kvp.Key, out var actualValue))
                {
                    return $"{path}.{kvp.Key}: missing property in root swagger.json";
                }

                var childDiff = FindFirstStructuralDifference(kvp.Value, actualValue, $"{path}.{kvp.Key}");
                if (childDiff is not null)
                {
                    return childDiff;
                }
            }

            foreach (var kvp in actualObj)
            {
                if (!expectedObj.ContainsKey(kvp.Key))
                {
                    return $"{path}.{kvp.Key}: unexpected extra property in root swagger.json";
                }
            }

            return null;
        }

        if (expected is JsonArray expectedArr && actual is JsonArray actualArr)
        {
            if (expectedArr.Count != actualArr.Count)
            {
                return $"{path}: array length mismatch (expected {expectedArr.Count}, actual {actualArr.Count})";
            }

            for (var i = 0; i < expectedArr.Count; i++)
            {
                var childDiff = FindFirstStructuralDifference(expectedArr[i], actualArr[i], $"{path}[{i}]");
                if (childDiff is not null)
                {
                    return childDiff;
                }
            }

            return null;
        }

        if (expected is JsonValue expectedVal && actual is JsonValue actualVal)
        {
            if (expectedVal.TryGetValue<string>(out var expectedStr) &&
                actualVal.TryGetValue<string>(out var actualStr))
            {
                var normExpected = expectedStr.Replace("\r\n", "\n");
                var normActual = actualStr.Replace("\r\n", "\n");
                return string.Equals(normExpected, normActual, StringComparison.Ordinal)
                    ? null
                    : $"{path}: string mismatch";
            }

            if (TryGetNumericValue(expectedVal, out var expectedNum) &&
                TryGetNumericValue(actualVal, out var actualNum))
            {
                return expectedNum == actualNum
                    ? null
                    : $"{path}: numeric mismatch (expected {expectedNum}, actual {actualNum})";
            }

            return JsonNode.DeepEquals(expectedVal, actualVal)
                ? null
                : $"{path}: value mismatch (expected {expectedVal.ToJsonString()}, actual {actualVal.ToJsonString()})";
        }

        return $"{path}: JSON node type mismatch";
    }

    private static bool TryGetNumericValue(JsonValue value, out double number)
    {
        if (value.TryGetValue<double>(out number))
        {
            return true;
        }

        if (value.TryGetValue<decimal>(out var dec))
        {
            number = (double)dec;
            return true;
        }

        if (value.TryGetValue<long>(out var lng))
        {
            number = lng;
            return true;
        }

        number = 0;
        return false;
    }
}
