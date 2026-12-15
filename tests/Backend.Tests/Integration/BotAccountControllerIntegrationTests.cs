using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace NetScope.Backend.Tests.Integration;

public sealed class BotAccountControllerIntegrationTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;

    public BotAccountControllerIntegrationTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task BotAccountEndpoints_WithoutJwt_Return401ProblemDetails()
    {
        using var client = _factory.CreateClient();

        var responses = await Task.WhenAll(
            client.PostAsync("/api/auth/me/bot/link-token", content: null),
            client.GetAsync("/api/auth/me/bot"),
            client.PutAsJsonAsync("/api/auth/me/bot/notifications", new { isEnabled = false }),
            client.DeleteAsync("/api/auth/me/bot"));

        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task BotAccountEndpoints_FullUserLifecycle_WorksWithJwtAndDeepLinkConfig()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Bot:Username", "NetScopeTestBot");
            builder.UseSetting("Bot:LinkTokenLifetimeMinutes", "5");
        });

        using var client = configuredFactory.CreateClient();
        var (userId, token) = await RegisterAndAuthenticateAsync(client, "bot_http_user");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Статус без привязки -> 200 OK, isLinked: false
        var initialStatusResponse = await client.GetAsync("/api/auth/me/bot");
        Assert.Equal(HttpStatusCode.OK, initialStatusResponse.StatusCode);
        var initialStatus = await initialStatusResponse.Content.ReadFromJsonAsync<BotAccountStatusDto>();
        Assert.NotNull(initialStatus);
        Assert.False(initialStatus.IsLinked);
        Assert.Null(initialStatus.BotUsername);
        Assert.False(initialStatus.IsNotificationsEnabled);
        Assert.Null(initialStatus.LinkedAt);

        // 2. Создание токена -> 201 Created с deepLink
        var createTokenResponse = await client.PostAsync("/api/auth/me/bot/link-token", content: null);
        Assert.Equal(HttpStatusCode.Created, createTokenResponse.StatusCode);
        var tokenDto = await createTokenResponse.Content.ReadFromJsonAsync<BotLinkTokenResponseDto>();
        Assert.NotNull(tokenDto);
        Assert.False(string.IsNullOrWhiteSpace(tokenDto.Token));
        Assert.Equal($"https://t.me/NetScopeTestBot?start={tokenDto.Token}", tokenDto.DeepLink);

        // 3. Попытка обновить уведомления или отвязаться до привязки -> 404 ProblemDetails (BOT_ACCOUNT_NOT_FOUND)
        var missingUpdateResponse = await client.PutAsJsonAsync("/api/auth/me/bot/notifications", new { isEnabled = false });
        Assert.Equal(HttpStatusCode.NotFound, missingUpdateResponse.StatusCode);
        Assert.True(missingUpdateResponse.Content.Headers.ContentType?.MediaType is "application/problem+json" or "application/json");
        var missingProblem = await missingUpdateResponse.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(missingProblem);
        Assert.Equal(404, missingProblem.Status);
        Assert.Equal("BOT_ACCOUNT_NOT_FOUND", missingProblem.Extensions["code"]?.ToString());
        Assert.False(string.IsNullOrWhiteSpace(missingProblem.Extensions["traceId"]?.ToString()));

        // 4. Невалидное тело PUT /notifications ({} без обязательного isEnabled) -> 400 ValidationProblemDetails
        using var emptyJsonContent = new StringContent("{}", Encoding.UTF8, "application/json");
        var invalidBodyResponse = await client.PutAsync("/api/auth/me/bot/notifications", emptyJsonContent);
        Assert.Equal(HttpStatusCode.BadRequest, invalidBodyResponse.StatusCode);
        Assert.True(invalidBodyResponse.Content.Headers.ContentType?.MediaType is "application/problem+json" or "application/json");
        var validationProblem = await invalidBodyResponse.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(validationProblem);
        Assert.Equal(400, validationProblem.Status);
        Assert.Equal("VALIDATION_FAILED", validationProblem.Extensions["code"]?.ToString());
        Assert.False(string.IsNullOrWhiteSpace(validationProblem.Extensions["traceId"]?.ToString()));

        // 5. Погашение токена через Application-сервис (маршрут /api/integrations/bot/link будет на этапе 3)
        using (var scope = configuredFactory.Services.CreateScope())
        {
            var botService = scope.ServiceProvider.GetRequiredService<BotIntegrationService>();
            await botService.RedeemLinkTokenAsync(tokenDto.Token, 44001L, 55001L, "telegram_user");
        }

        // 6. Получение статуса после привязки -> 200 OK
        var linkedStatusResponse = await client.GetAsync("/api/auth/me/bot");
        Assert.Equal(HttpStatusCode.OK, linkedStatusResponse.StatusCode);
        var linkedStatus = await linkedStatusResponse.Content.ReadFromJsonAsync<BotAccountStatusDto>();
        Assert.NotNull(linkedStatus);
        Assert.True(linkedStatus.IsLinked);
        Assert.Equal("telegram_user", linkedStatus.BotUsername);
        Assert.True(linkedStatus.IsNotificationsEnabled);
        Assert.NotNull(linkedStatus.LinkedAt);

        // 7. Отключение уведомлений -> 200 OK, even if extra userId field passed in body it is ignored
        var updateResponse = await client.PutAsJsonAsync("/api/auth/me/bot/notifications", new { isEnabled = false, userId = 999999 });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updatedStatus = await updateResponse.Content.ReadFromJsonAsync<BotAccountStatusDto>();
        Assert.NotNull(updatedStatus);
        Assert.True(updatedStatus.IsLinked);
        Assert.False(updatedStatus.IsNotificationsEnabled);

        // 8. Отвязка -> 204 No Content
        var unlinkResponse = await client.DeleteAsync("/api/auth/me/bot");
        Assert.Equal(HttpStatusCode.NoContent, unlinkResponse.StatusCode);

        // 9. Повторный статус после отвязки -> 200 OK, isLinked: false
        var afterUnlinkStatus = await client.GetFromJsonAsync<BotAccountStatusDto>("/api/auth/me/bot");
        Assert.NotNull(afterUnlinkStatus);
        Assert.False(afterUnlinkStatus.IsLinked);

        // 10. Повторное удаление -> 404 BOT_ACCOUNT_NOT_FOUND
        var secondUnlink = await client.DeleteAsync("/api/auth/me/bot");
        Assert.Equal(HttpStatusCode.NotFound, secondUnlink.StatusCode);
    }

    [Fact]
    public async Task CreateLinkToken_WhenBotUsernameNotConfigured_ReturnsNullDeepLink()
    {
        await _factory.ResetDatabaseAsync();

        using var client = _factory.CreateClient();
        var (_, token) = await RegisterAndAuthenticateAsync(client, "bot_no_username_user");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.PostAsync("/api/auth/me/bot/link-token", content: null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var dto = await response.Content.ReadFromJsonAsync<BotLinkTokenResponseDto>();
        Assert.NotNull(dto);
        Assert.False(string.IsNullOrWhiteSpace(dto.Token));
        Assert.Null(dto.DeepLink);
    }

    [Fact]
    public async Task BotAccountEndpoints_NeverOperateOnOtherUsers_EvenWhenQueryOrBodySpecifiesAnotherUserId()
    {
        await _factory.ResetDatabaseAsync();

        using var client1 = _factory.CreateClient();
        using var client2 = _factory.CreateClient();

        var (user1Id, token1) = await RegisterAndAuthenticateAsync(client1, "isolation_user_1");
        var (user2Id, token2) = await RegisterAndAuthenticateAsync(client2, "isolation_user_2");

        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token1);
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token2);

        // Привязываем user1
        var createResp1 = await client1.PostAsync("/api/auth/me/bot/link-token", content: null);
        var token1Dto = await createResp1.Content.ReadFromJsonAsync<BotLinkTokenResponseDto>();
        using (var scope = _factory.Services.CreateScope())
        {
            var botService = scope.ServiceProvider.GetRequiredService<BotIntegrationService>();
            await botService.RedeemLinkTokenAsync(token1Dto!.Token, 111001L, 222001L, "user1_bot");
        }

        // user2 пытается отключить уведомления или удалить привязку, передав userId=user1Id
        var spoofUpdate = await client2.PutAsJsonAsync($"/api/auth/me/bot/notifications?userId={user1Id}", new { isEnabled = false, userId = user1Id });
        Assert.Equal(HttpStatusCode.NotFound, spoofUpdate.StatusCode);

        var spoofDelete = await client2.DeleteAsync($"/api/auth/me/bot?userId={user1Id}");
        Assert.Equal(HttpStatusCode.NotFound, spoofDelete.StatusCode);

        // Привязка user1 осталась нетронутой
        var user1Status = await client1.GetFromJsonAsync<BotAccountStatusDto>("/api/auth/me/bot");
        Assert.NotNull(user1Status);
        Assert.True(user1Status.IsLinked);
        Assert.True(user1Status.IsNotificationsEnabled);
        Assert.NotEqual(user1Id, user2Id);
    }

    private async Task<(int UserId, string Token)> RegisterAndAuthenticateAsync(HttpClient client, string username)
    {
        var registerResp = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = username,
            Password = "Password123!"
        });
        registerResp.EnsureSuccessStatusCode();

        var auth = await registerResp.Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.NotNull(auth);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Username == username);

        return (user.Id, auth.AccessToken);
    }
}
