using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.RateLimiting;
using NetScope.Backend.Api.Authentication;
using NetScope.Backend.Api.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Xunit;

namespace NetScope.Backend.Tests;

public sealed class BotApiKeyAuthenticationTests
{
    private const string ValidBotKey = "bot-service-secret-key-at-least-32-chars!";
    private const string JwtKey = "jwt-signing-secret-key-at-least-32-chars!";
    private const string EncryptionKey = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";

    private sealed class CapturedLoggerProvider : ILoggerProvider
    {
        public List<string> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => new CapturedLogger(Messages);

        public void Dispose() { }

        private sealed class CapturedLogger(List<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                messages.Add(formatter(state, exception));
            }
        }
    }

    private static async Task<(IHost Host, HttpClient Client, CapturedLoggerProvider LoggerProvider)> CreateTestServerAsync(
        string? configuredBotKey,
        string? jwtKey = JwtKey,
        string? encryptionKey = EncryptionKey)
    {
        var loggerProvider = new CapturedLoggerProvider();

        var configValues = new Dictionary<string, string?>
        {
            ["Jwt:Key"] = jwtKey,
            ["Security:TokenEncryptionKey"] = encryptionKey
        };

        if (configuredBotKey is not null)
        {
            configValues[BotApiKeyAuthenticationDefaults.ConfigurationKeyPath] = configuredBotKey;
        }

        var builder = new HostBuilder()
            .ConfigureWebHost(webHost =>
            {
                webHost.UseTestServer();
                webHost.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(configValues);
                });
                webHost.ConfigureLogging(logging =>
                {
                    logging.ClearProviders();
                    logging.AddProvider(loggerProvider);
                });
                webHost.ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddAuthentication("DefaultDummy")
                        .AddScheme<BotApiKeyAuthenticationOptions, BotApiKeyAuthenticationHandler>(
                            BotApiKeyAuthenticationDefaults.AuthenticationScheme,
                            _ => { });

                    services.AddAuthorization(options =>
                    {
                        options.AddPolicy(BotApiKeyAuthenticationDefaults.BotPolicy, policy =>
                        {
                            policy.AddAuthenticationSchemes(BotApiKeyAuthenticationDefaults.AuthenticationScheme);
                            policy.RequireAuthenticatedUser();
                            policy.RequireClaim(
                                BotApiKeyAuthenticationDefaults.ServiceClaimType,
                                BotApiKeyAuthenticationDefaults.ServiceClaimValue);
                        });
                    });
                });
                webHost.Configure(app =>
                {
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.UseEndpoints(endpoints =>
                    {
                        endpoints.MapGet("/api/integrations/bot/probe", async context =>
                        {
                            var isAdmin = context.User.IsInRole("Admin");
                            var hasUserId = context.User.HasClaim(c => c.Type == ClaimTypes.NameIdentifier);
                            var scope = context.User.FindFirstValue(BotApiKeyAuthenticationDefaults.ServiceClaimType);

                            await context.Response.WriteAsJsonAsync(new
                            {
                                authenticated = context.User.Identity?.IsAuthenticated ?? false,
                                scheme = context.User.Identity?.AuthenticationType,
                                isAdmin,
                                hasUserId,
                                scope
                            });
                        }).RequireAuthorization(BotApiKeyAuthenticationDefaults.BotPolicy);
                    });
                });
            });

        var host = await builder.StartAsync();
        return (host, host.GetTestClient(), loggerProvider);
    }

    [Fact]
    public async Task Request_WithoutHeader_Returns401ProblemDetails()
    {
        var (host, client, _) = await CreateTestServerAsync(ValidBotKey);
        using (host)
        using (client)
        {
            var response = await client.GetAsync("/api/integrations/bot/probe");

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

            var body = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            Assert.Equal(401, doc.RootElement.GetProperty("status").GetInt32());
            Assert.Equal(ApiErrorCodes.Unauthorized, doc.RootElement.GetProperty("code").GetString());
            Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("traceId").GetString()));
            Assert.DoesNotContain(ValidBotKey, body, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Request_WithEmptyOrWhitespaceKey_Returns401_AndNeverLogsSecrets(string emptyKey)
    {
        var (host, client, loggerProvider) = await CreateTestServerAsync(ValidBotKey);
        using (host)
        using (client)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/integrations/bot/probe");
            request.Headers.Add(BotApiKeyAuthenticationDefaults.HeaderName, emptyKey);

            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain(ValidBotKey, body, StringComparison.Ordinal);
            Assert.All(loggerProvider.Messages, msg => Assert.DoesNotContain(ValidBotKey, msg, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Request_WithWrongKey_Returns401_AndNeverLeaksProvidedOrExpectedKey()
    {
        const string WrongKey = "wrong-incoming-bot-api-key-secret-999";
        var (host, client, loggerProvider) = await CreateTestServerAsync(ValidBotKey);
        using (host)
        using (client)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/integrations/bot/probe");
            request.Headers.Add(BotApiKeyAuthenticationDefaults.HeaderName, WrongKey);

            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain(ValidBotKey, body, StringComparison.Ordinal);
            Assert.DoesNotContain(WrongKey, body, StringComparison.Ordinal);
            Assert.All(loggerProvider.Messages, msg =>
            {
                Assert.DoesNotContain(ValidBotKey, msg, StringComparison.Ordinal);
                Assert.DoesNotContain(WrongKey, msg, StringComparison.Ordinal);
            });
        }
    }

    [Fact]
    public async Task Request_WithMultipleHeaders_Returns401()
    {
        var (host, client, _) = await CreateTestServerAsync(ValidBotKey);
        using (host)
        using (client)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/integrations/bot/probe");
            request.Headers.Add(BotApiKeyAuthenticationDefaults.HeaderName, ValidBotKey);
            request.Headers.Add(BotApiKeyAuthenticationDefaults.HeaderName, ValidBotKey);

            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task Request_WithValidKey_Succeeds_WithoutAdminRoleOrUserId_AndNeverLogsKey()
    {
        var (host, client, loggerProvider) = await CreateTestServerAsync(ValidBotKey);
        using (host)
        using (client)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/integrations/bot/probe");
            request.Headers.Add(BotApiKeyAuthenticationDefaults.HeaderName, ValidBotKey);

            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var body = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            Assert.True(doc.RootElement.GetProperty("authenticated").GetBoolean());
            Assert.Equal(BotApiKeyAuthenticationDefaults.AuthenticationScheme, doc.RootElement.GetProperty("scheme").GetString());
            Assert.False(doc.RootElement.GetProperty("isAdmin").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("hasUserId").GetBoolean());
            Assert.Equal(BotApiKeyAuthenticationDefaults.ServiceClaimValue, doc.RootElement.GetProperty("scope").GetString());

            Assert.All(loggerProvider.Messages, msg => Assert.DoesNotContain(ValidBotKey, msg, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("short-key")]
    [InlineData("  bot-service-secret-key-with-leading-space")]
    [InlineData(JwtKey)]
    [InlineData(EncryptionKey)]
    public async Task Request_WithMissingOrInvalidServerConfiguration_FailsClosedWith401(string? invalidConfiguredKey)
    {
        var incomingKey = string.IsNullOrWhiteSpace(invalidConfiguredKey) ? ValidBotKey : invalidConfiguredKey;
        var (host, client, loggerProvider) = await CreateTestServerAsync(invalidConfiguredKey);
        using (host)
        using (client)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/integrations/bot/probe");
            request.Headers.Add(BotApiKeyAuthenticationDefaults.HeaderName, incomingKey);

            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

            var body = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain(incomingKey, body, StringComparison.Ordinal);
            Assert.All(loggerProvider.Messages, msg => Assert.DoesNotContain(incomingKey, msg, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task BotIntegrationPolicy_AllowsBurstOf60_AndRejects61stWith429AndRetryAfter()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, cancellationToken) =>
            {
                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                context.HttpContext.Response.ContentType = "application/problem+json";

                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                }

                var problemDetails = new ProblemDetails { Status = StatusCodes.Status429TooManyRequests };
                problemDetails.Extensions["code"] = ApiErrorCodes.RateLimitExceeded;
                await context.HttpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
            };

            options.AddPolicy(RateLimitingPolicies.BotIntegrationPolicy, httpContext =>
            {
                var remoteIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                return RateLimitPartition.GetTokenBucketLimiter(
                    remoteIp,
                    _ => new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = 60,
                        TokensPerPeriod = 10,
                        ReplenishmentPeriod = TimeSpan.FromSeconds(1),
                        AutoReplenishment = true,
                        QueueLimit = 0,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                    });
            });
        });

        using var provider = services.BuildServiceProvider();
        var appBuilder = new ApplicationBuilder(provider);
        appBuilder.UseRateLimiter();
        appBuilder.Run(ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status200OK;
            return Task.CompletedTask;
        });

        var pipeline = appBuilder.Build();
        var ip = IPAddress.Parse("10.10.10.10");

        for (var i = 1; i <= 60; i++)
        {
            var ctx = CreateRateLimitContext(ip);
            await pipeline(ctx);
            Assert.Equal(StatusCodes.Status200OK, ctx.Response.StatusCode);
        }

        var rejectedCtx = CreateRateLimitContext(ip);
        await pipeline(rejectedCtx);
        Assert.Equal(StatusCodes.Status429TooManyRequests, rejectedCtx.Response.StatusCode);
        Assert.True(rejectedCtx.Response.Headers.ContainsKey("Retry-After"));
    }

    private static DefaultHttpContext CreateRateLimitContext(IPAddress ip)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = ip;
        context.Request.Path = "/api/integrations/bot/projects";
        context.Response.Body = new MemoryStream();
        context.SetEndpoint(new Endpoint(
            _ => Task.CompletedTask,
            new EndpointMetadataCollection(new EnableRateLimitingAttribute(RateLimitingPolicies.BotIntegrationPolicy)),
            "bot"));
        return context;
    }
}
