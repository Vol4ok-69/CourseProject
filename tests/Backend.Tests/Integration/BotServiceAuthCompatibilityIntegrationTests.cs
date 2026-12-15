using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using NetScope.Backend.Api.Authentication;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace NetScope.Backend.Tests.Integration;

public sealed class BotServiceAuthCompatibilityIntegrationTests : IClassFixture<ApiWebApplicationFactory>
{
    private const string ConfiguredBotApiKey = "integration-test-bot-service-key-32chars!";
    private readonly ApiWebApplicationFactory _factory;

    public BotServiceAuthCompatibilityIntegrationTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task ApiHost_RegistersBotApiKeyScheme_BotPolicy_AndBotAccessService_WithoutBreakingJwtDefault()
    {
        using var scope = _factory.Services.CreateScope();

        var schemeProvider = scope.ServiceProvider.GetRequiredService<IAuthenticationSchemeProvider>();
        var defaultAuthScheme = await schemeProvider.GetDefaultAuthenticateSchemeAsync();
        var botScheme = await schemeProvider.GetSchemeAsync(BotApiKeyAuthenticationDefaults.AuthenticationScheme);

        Assert.NotNull(defaultAuthScheme);
        Assert.Equal(JwtBearerDefaults.AuthenticationScheme, defaultAuthScheme.Name);
        Assert.NotNull(botScheme);
        Assert.Equal(typeof(BotApiKeyAuthenticationHandler), botScheme.HandlerType);

        var policyProvider = scope.ServiceProvider.GetRequiredService<IAuthorizationPolicyProvider>();
        var botPolicy = await policyProvider.GetPolicyAsync(BotApiKeyAuthenticationDefaults.BotPolicy);

        Assert.NotNull(botPolicy);
        Assert.Contains(BotApiKeyAuthenticationDefaults.AuthenticationScheme, botPolicy.AuthenticationSchemes);

        var botAccessService = scope.ServiceProvider.GetService<BotAccessService>();
        Assert.NotNull(botAccessService);
    }

    [Fact]
    public async Task UserAndJwtProtectedRoutes_DoNotAcceptBotServiceKey()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(BotApiKeyAuthenticationDefaults.ConfigurationKeyPath, ConfiguredBotApiKey);
        });

        using var client = configuredFactory.CreateClient();
        client.DefaultRequestHeaders.Add(BotApiKeyAuthenticationDefaults.HeaderName, ConfiguredBotApiKey);

        var endpoints = new[]
        {
            new HttpRequestMessage(HttpMethod.Get, "/api/auth/me"),
            new HttpRequestMessage(HttpMethod.Get, "/api/auth/me/bot"),
            new HttpRequestMessage(HttpMethod.Post, "/api/auth/me/bot/link-token"),
            new HttpRequestMessage(HttpMethod.Put, "/api/auth/me/bot/notifications")
            {
                Content = JsonContent.Create(new { isEnabled = false })
            },
            new HttpRequestMessage(HttpMethod.Delete, "/api/auth/me/bot"),
            new HttpRequestMessage(HttpMethod.Get, "/api/projects")
        };

        foreach (var request in endpoints)
        {
            using (request)
            {
                var response = await client.SendAsync(request);
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            }
        }
    }

    [Fact]
    public async Task BotPolicyEndpoint_RejectsUserJwt_AndAcceptsValidBotKey()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(BotApiKeyAuthenticationDefaults.ConfigurationKeyPath, ConfiguredBotApiKey);
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IStartupFilter>(new TestBotPolicyRouteStartupFilter());
            });
        });

        using var client = configuredFactory.CreateClient();

        // 1. Получаем реальный JWT пользователя
        var regResp = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = "jwt_vs_bot_user",
            Password = "Password123!"
        });
        regResp.EnsureSuccessStatusCode();
        var auth = await regResp.Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.NotNull(auth);

        // 2. С этим JWT пользовательский маршрут /api/auth/me/bot работает
        using (var userReq = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me/bot"))
        {
            userReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
            var userResp = await client.SendAsync(userReq);
            Assert.Equal(HttpStatusCode.OK, userResp.StatusCode);
        }

        // 3. Но с этим же JWT маршрут с политикой BotPolicy возвращает 401
        using (var jwtToBotReq = new HttpRequestMessage(HttpMethod.Get, "/__test/bot-policy-probe"))
        {
            jwtToBotReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
            var jwtToBotResp = await client.SendAsync(jwtToBotReq);
            Assert.Equal(HttpStatusCode.Unauthorized, jwtToBotResp.StatusCode);
        }

        // 4. А с корректным X-NetScope-Bot-Key маршрут с BotPolicy возвращает 200
        using (var botKeyReq = new HttpRequestMessage(HttpMethod.Get, "/__test/bot-policy-probe"))
        {
            botKeyReq.Headers.Add(BotApiKeyAuthenticationDefaults.HeaderName, ConfiguredBotApiKey);
            var botKeyResp = await client.SendAsync(botKeyReq);
            Assert.Equal(HttpStatusCode.OK, botKeyResp.StatusCode);
        }
    }

    private sealed class TestBotPolicyRouteStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                next(app);
                app.UseEndpoints(endpoints =>
                {
                    endpoints.MapGet("/__test/bot-policy-probe", () => Results.Ok(new { ok = true }))
                        .RequireAuthorization(BotApiKeyAuthenticationDefaults.BotPolicy);
                });
            };
        }
    }
}
