using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using NetScope.Backend.Api.Authentication;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace NetScope.Backend.Tests.Integration;

public sealed class BotLinkControllerIntegrationTests : IClassFixture<ApiWebApplicationFactory>
{
    private const string ConfiguredBotApiKey = "stage7-bot-link-test-service-key-32chars!";
    private readonly ApiWebApplicationFactory _factory;

    public BotLinkControllerIntegrationTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PostBotLink_RequiresBotKey_RedeemsToken_AndRejectsReuse()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(BotApiKeyAuthenticationDefaults.ConfigurationKeyPath, ConfiguredBotApiKey);
        });

        using var userClient = configuredFactory.CreateClient();
        var registerResp = await userClient.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = "bot_link_endpoint_user",
            Password = "Password123!"
        });
        registerResp.EnsureSuccessStatusCode();
        var auth = await registerResp.Content.ReadFromJsonAsync<AuthResponseDto>();
        userClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        var tokenResp = await userClient.PostAsync("/api/auth/me/bot/link-token", content: null);
        tokenResp.EnsureSuccessStatusCode();
        var tokenDto = await tokenResp.Content.ReadFromJsonAsync<BotLinkTokenResponseDto>();
        Assert.NotNull(tokenDto);

        // Без сервисного ключа -> 401
        using var anonymousClient = configuredFactory.CreateClient();
        var unauthResp = await anonymousClient.PostAsJsonAsync("/api/integrations/bot/link", new
        {
            token = tokenDto.Token,
            botUserId = 123001L,
            botChatId = 456001L,
            botUsername = "tg_user"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);

        // С валидным ключом -> 200 OK
        using var botClient = configuredFactory.CreateClient();
        botClient.DefaultRequestHeaders.Add(BotApiKeyAuthenticationDefaults.HeaderName, ConfiguredBotApiKey);

        var linkResp = await botClient.PostAsJsonAsync("/api/integrations/bot/link", new
        {
            token = tokenDto.Token,
            botUserId = 123001L,
            botChatId = 456001L,
            botUsername = "tg_user"
        });
        Assert.Equal(HttpStatusCode.OK, linkResp.StatusCode);
        var linked = await linkResp.Content.ReadFromJsonAsync<BotAccountStatusDto>();
        Assert.NotNull(linked);
        Assert.True(linked.IsLinked);
        Assert.True(linked.IsNotificationsEnabled);

        // Повторное использование токена -> 409 Conflict
        var reuseResp = await botClient.PostAsJsonAsync("/api/integrations/bot/link", new
        {
            token = tokenDto.Token,
            botUserId = 123001L,
            botChatId = 456001L,
            botUsername = "tg_user"
        });
        Assert.Equal(HttpStatusCode.Conflict, reuseResp.StatusCode);
    }

    [Fact]
    public async Task DeleteBotLink_ValidatesAuthAndHeader_UnlinksAndCancelsPendingNotifications()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(BotApiKeyAuthenticationDefaults.ConfigurationKeyPath, ConfiguredBotApiKey);
        });

        using var userClient = configuredFactory.CreateClient();
        var registerResp = await userClient.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = "bot_unlink_endpoint_user",
            Password = "Password123!"
        });
        registerResp.EnsureSuccessStatusCode();
        var auth = await registerResp.Content.ReadFromJsonAsync<AuthResponseDto>();
        userClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);

        var tokenResp = await userClient.PostAsync("/api/auth/me/bot/link-token", content: null);
        tokenResp.EnsureSuccessStatusCode();
        var tokenDto = await tokenResp.Content.ReadFromJsonAsync<BotLinkTokenResponseDto>();
        Assert.NotNull(tokenDto);

        const long botUserId = 999001L;

        // Без X-NetScope-Bot-Key -> 401
        using var anonymousClient = configuredFactory.CreateClient();
        var unauthResp = await anonymousClient.DeleteAsync("/api/integrations/bot/link");
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);

        // С валидным ключом
        using var botClient = configuredFactory.CreateClient();
        botClient.DefaultRequestHeaders.Add(BotApiKeyAuthenticationDefaults.HeaderName, ConfiguredBotApiKey);

        // Без X-NetScope-Bot-User-Id -> 400 VALIDATION_FAILED
        var missingHeaderResp = await botClient.DeleteAsync("/api/integrations/bot/link");
        Assert.Equal(HttpStatusCode.BadRequest, missingHeaderResp.StatusCode);
        using (var doc = JsonDocument.Parse(await missingHeaderResp.Content.ReadAsStringAsync()))
        {
            Assert.Equal("VALIDATION_FAILED", doc.RootElement.GetProperty("code").GetString());
        }

        // Невалидный X-NetScope-Bot-User-Id -> 400 VALIDATION_FAILED
        using (var invalidReq = new HttpRequestMessage(HttpMethod.Delete, "/api/integrations/bot/link"))
        {
            invalidReq.Headers.Add(BotApiKeyAuthenticationDefaults.BotUserIdHeaderName, "not-a-number");
            var invalidResp = await botClient.SendAsync(invalidReq);
            Assert.Equal(HttpStatusCode.BadRequest, invalidResp.StatusCode);
            using var doc = JsonDocument.Parse(await invalidResp.Content.ReadAsStringAsync());
            Assert.Equal("VALIDATION_FAILED", doc.RootElement.GetProperty("code").GetString());
        }

        // Непривязанный BotUserId -> 404 BOT_ACCOUNT_NOT_FOUND
        using (var notFoundReq = new HttpRequestMessage(HttpMethod.Delete, "/api/integrations/bot/link"))
        {
            notFoundReq.Headers.Add(BotApiKeyAuthenticationDefaults.BotUserIdHeaderName, botUserId.ToString());
            var notFoundResp = await botClient.SendAsync(notFoundReq);
            Assert.Equal(HttpStatusCode.NotFound, notFoundResp.StatusCode);
            using var doc = JsonDocument.Parse(await notFoundResp.Content.ReadAsStringAsync());
            Assert.Equal("BOT_ACCOUNT_NOT_FOUND", doc.RootElement.GetProperty("code").GetString());
        }

        // Привязываем аккаунт и создаём ожидающее уведомление в Outbox
        var linkResp = await botClient.PostAsJsonAsync("/api/integrations/bot/link", new
        {
            token = tokenDto.Token,
            botUserId,
            botChatId = 888001L,
            botUsername = "tg_unlink"
        });
        linkResp.EnsureSuccessStatusCode();

        int notificationId;
        await using (var scope = configuredFactory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var account = await db.BotAccounts.SingleAsync(a => a.BotUserId == botUserId);
            var notification = new BotNotification
            {
                UserId = account.UserId,
                BotAccountId = account.Id,
                NotificationType = BotNotificationType.AnalysisCompleted,
                Payload = "{\"schemaVersion\":1}",
                Status = BotNotificationStatus.Pending,
                Attempts = 0,
                CreatedAt = DateTime.UtcNow,
                NextAttemptAt = DateTime.UtcNow
            };
            db.BotNotifications.Add(notification);
            await db.SaveChangesAsync();
            notificationId = notification.Id;
        }

        // Успешная отвязка -> 204 No Content
        using (var unlinkReq = new HttpRequestMessage(HttpMethod.Delete, "/api/integrations/bot/link"))
        {
            unlinkReq.Headers.Add(BotApiKeyAuthenticationDefaults.BotUserIdHeaderName, botUserId.ToString());
            var unlinkResp = await botClient.SendAsync(unlinkReq);
            Assert.Equal(HttpStatusCode.NoContent, unlinkResp.StatusCode);
        }

        // Проверяем, что привязка удалена, а уведомление переведено в Cancelled
        await using (var scope = configuredFactory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.BotAccounts.AnyAsync(a => a.BotUserId == botUserId));
            var notification = await db.BotNotifications.SingleAsync(n => n.Id == notificationId);
            Assert.Equal(BotNotificationStatus.Cancelled, notification.Status);
        }

        // Повторный DELETE -> 404
        using (var secondUnlinkReq = new HttpRequestMessage(HttpMethod.Delete, "/api/integrations/bot/link"))
        {
            secondUnlinkReq.Headers.Add(BotApiKeyAuthenticationDefaults.BotUserIdHeaderName, botUserId.ToString());
            var secondUnlinkResp = await botClient.SendAsync(secondUnlinkReq);
            Assert.Equal(HttpStatusCode.NotFound, secondUnlinkResp.StatusCode);
        }

        // Запрос к /api/integrations/bot/projects -> 404
        using (var projectsReq = new HttpRequestMessage(HttpMethod.Get, "/api/integrations/bot/projects"))
        {
            projectsReq.Headers.Add(BotApiKeyAuthenticationDefaults.BotUserIdHeaderName, botUserId.ToString());
            var projectsResp = await botClient.SendAsync(projectsReq);
            Assert.Equal(HttpStatusCode.NotFound, projectsResp.StatusCode);
        }
    }
}
