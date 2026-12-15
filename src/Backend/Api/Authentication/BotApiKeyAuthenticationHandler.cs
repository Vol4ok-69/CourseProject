using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using NetScope.Backend.Api.Common;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace NetScope.Backend.Api.Authentication;

/// <summary>
/// Обработчик сервисной аутентификации внешнего Bot-клиента по заголовку <c>X-NetScope-Bot-Key</c>.
/// </summary>
public sealed class BotApiKeyAuthenticationHandler(
    IOptionsMonitor<BotApiKeyAuthenticationOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IConfiguration configuration)
    : AuthenticationHandler<BotApiKeyAuthenticationOptions>(options, logger, encoder)
{
    private readonly IConfiguration _configuration = configuration
        ?? throw new ArgumentNullException(nameof(configuration));

    /// <summary>
    /// Проверяет наличие и валидность сервисного ключа Bot в заголовке <c>X-NetScope-Bot-Key</c>
    /// с использованием криптографического сравнения за постоянное время.
    /// </summary>
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(BotApiKeyAuthenticationDefaults.HeaderName, out var headerValues) ||
            headerValues.Count == 0)
        {
            Logger.LogWarning("Ошибка сервисной аутентификации Bot: отсутствует заголовок ключа.");
            return Task.FromResult(AuthenticateResult.Fail("Требуется заголовок сервисного ключа Bot."));
        }

        if (headerValues.Count > 1)
        {
            Logger.LogWarning("Ошибка сервисной аутентификации Bot: передано несколько заголовков ключа.");
            return Task.FromResult(AuthenticateResult.Fail("Недопустимое количество заголовков сервисного ключа Bot."));
        }

        var providedKey = headerValues[0];
        if (string.IsNullOrWhiteSpace(providedKey))
        {
            Logger.LogWarning("Ошибка сервисной аутентификации Bot: передан пустой ключ.");
            return Task.FromResult(AuthenticateResult.Fail("Сервисный ключ Bot не может быть пустым."));
        }

        if (!TryGetValidatedExpectedKey(out var expectedKey))
        {
            Logger.LogWarning("Ошибка сервисной аутентификации Bot: сервисный ключ в конфигурации сервера не задан или некорректен.");
            return Task.FromResult(AuthenticateResult.Fail("Сервисная аутентификация Bot недоступна."));
        }

        if (!FixedTimeEqualsSha256(expectedKey, providedKey))
        {
            Logger.LogWarning("Ошибка сервисной аутентификации Bot: передан неверный ключ.");
            return Task.FromResult(AuthenticateResult.Fail("Недействительный сервисный ключ Bot."));
        }

        var claims = new[]
        {
            new Claim(ClaimTypes.Name, BotApiKeyAuthenticationDefaults.ServicePrincipalName),
            new Claim(BotApiKeyAuthenticationDefaults.ServiceClaimType, BotApiKeyAuthenticationDefaults.ServiceClaimValue)
        };

        var identity = new ClaimsIdentity(claims, Scheme.Name);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, Scheme.Name);

        Logger.LogInformation("Успешная сервисная аутентификация Bot-клиента.");

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    /// <summary>
    /// Формирует ответ 401 Unauthorized в формате RFC 9457 ProblemDetails без раскрытия деталей секрета.
    /// </summary>
    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        if (Response.HasStarted)
        {
            return;
        }

        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.ContentType = "application/problem+json";

        var traceId = Context.TraceIdentifier ?? Guid.NewGuid().ToString();
        var instance = Request.Path.Value ?? string.Empty;

        var problemDetails = new ProblemDetails
        {
            Status = StatusCodes.Status401Unauthorized,
            Title = "Требуется аутентификация",
            Detail = "Для доступа к сервисному ресурсу Bot необходимо предоставить действительный ключ аутентификации.",
            Instance = instance,
            Type = "https://httpstatuses.com/401"
        };
        problemDetails.Extensions["code"] = ApiErrorCodes.Unauthorized;
        problemDetails.Extensions["traceId"] = traceId;

        await Response.WriteAsJsonAsync(
            problemDetails,
            options: (JsonSerializerOptions?)null,
            contentType: "application/problem+json",
            cancellationToken: Context.RequestAborted);
    }

    /// <summary>
    /// Формирует ответ 403 Forbidden в формате RFC 9457 ProblemDetails.
    /// </summary>
    protected override async Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        if (Response.HasStarted)
        {
            return;
        }

        Response.StatusCode = StatusCodes.Status403Forbidden;
        Response.ContentType = "application/problem+json";

        var traceId = Context.TraceIdentifier ?? Guid.NewGuid().ToString();
        var instance = Request.Path.Value ?? string.Empty;

        var problemDetails = new ProblemDetails
        {
            Status = StatusCodes.Status403Forbidden,
            Title = "Доступ запрещен",
            Detail = "У вас недостаточно прав для выполнения данной операции.",
            Instance = instance,
            Type = "https://httpstatuses.com/403"
        };
        problemDetails.Extensions["code"] = ApiErrorCodes.Forbidden;
        problemDetails.Extensions["traceId"] = traceId;

        await Response.WriteAsJsonAsync(
            problemDetails,
            options: (JsonSerializerOptions?)null,
            contentType: "application/problem+json",
            cancellationToken: Context.RequestAborted);
    }

    private bool TryGetValidatedExpectedKey(out string expectedKey)
    {
        var raw = _configuration[BotApiKeyAuthenticationDefaults.ConfigurationKeyPath];
        if (string.IsNullOrWhiteSpace(raw) ||
            !string.Equals(raw, raw.Trim(), StringComparison.Ordinal) ||
            raw.Length < BotApiKeyAuthenticationDefaults.MinimumKeyLength)
        {
            expectedKey = string.Empty;
            return false;
        }

        var jwtKey = _configuration["Jwt:Key"];
        if (!string.IsNullOrEmpty(jwtKey) && FixedTimeEqualsSha256(raw, jwtKey))
        {
            expectedKey = string.Empty;
            return false;
        }

        var tokenEncryptionKey = _configuration["Security:TokenEncryptionKey"];
        if (!string.IsNullOrEmpty(tokenEncryptionKey) && FixedTimeEqualsSha256(raw, tokenEncryptionKey))
        {
            expectedKey = string.Empty;
            return false;
        }

        expectedKey = raw;
        return true;
    }

    private static bool FixedTimeEqualsSha256(string left, string right)
    {
        Span<byte> leftHash = stackalloc byte[SHA256.HashSizeInBytes];
        Span<byte> rightHash = stackalloc byte[SHA256.HashSizeInBytes];

        SHA256.HashData(Encoding.UTF8.GetBytes(left), leftHash);
        SHA256.HashData(Encoding.UTF8.GetBytes(right), rightHash);

        return CryptographicOperations.FixedTimeEquals(leftHash, rightHash);
    }
}
