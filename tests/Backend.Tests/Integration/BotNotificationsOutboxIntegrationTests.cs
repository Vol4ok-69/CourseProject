using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetScope.Backend.Api.Authentication;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace NetScope.Backend.Tests.Integration;

public sealed class BotNotificationsOutboxIntegrationTests : IClassFixture<ApiWebApplicationFactory>
{
    private const string ConfiguredBotApiKey = "stage5-outbox-integration-test-key-32chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ApiWebApplicationFactory _factory;

    public BotNotificationsOutboxIntegrationTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task OutboxEndpoints_RejectMissingOrInvalidApiKey_Jwt_AndInvalidPayloads()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = CreateConfiguredFactory();
        using var anonymousClient = configuredFactory.CreateClient();
        var (_, userJwt) = await RegisterAndAuthenticateAsync(anonymousClient, "outbox_auth_user");

        // 1. Без ключа -> 401
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymousClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 5 })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymousClient.PostAsJsonAsync("/api/integrations/bot/notifications/1/ack", new { claimToken = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymousClient.PostAsJsonAsync("/api/integrations/bot/notifications/1/retry", new { claimToken = Guid.NewGuid(), error = "err" })).StatusCode);

        // 2. Неверный ключ -> 401
        using (var wrongKeyClient = configuredFactory.CreateClient())
        {
            wrongKeyClient.DefaultRequestHeaders.Add(BotApiKeyAuthenticationDefaults.HeaderName, "wrong-key");
            var wrongResp = await wrongKeyClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 5 });
            Assert.Equal(HttpStatusCode.Unauthorized, wrongResp.StatusCode);
        }

        // 3. JWT пользователя вместо сервисного ключа -> 401
        using (var jwtClient = configuredFactory.CreateClient())
        {
            jwtClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userJwt);
            var jwtResp = await jwtClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 5 });
            Assert.Equal(HttpStatusCode.Unauthorized, jwtResp.StatusCode);
        }

        // 4. Валидный ключ, но невалидные входные данные -> 400
        using var botClient = CreateBotClient(configuredFactory);

        var invalidBatchResp = await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 0 });
        Assert.Equal(HttpStatusCode.BadRequest, invalidBatchResp.StatusCode);

        var emptyAckResp = await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/1/ack", new { });
        Assert.Equal(HttpStatusCode.BadRequest, emptyAckResp.StatusCode);

        var guidEmptyAckResp = await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/1/ack", new { claimToken = Guid.Empty });
        Assert.Equal(HttpStatusCode.BadRequest, guidEmptyAckResp.StatusCode);

        var guidEmptyRetryResp = await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/1/retry", new { claimToken = Guid.Empty, error = "fail" });
        Assert.Equal(HttpStatusCode.BadRequest, guidEmptyRetryResp.StatusCode);

        // 5. Несуществующий notificationId -> 404 BOT_NOTIFICATION_NOT_FOUND
        var missingAckResp = await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/999999/ack", new { claimToken = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.NotFound, missingAckResp.StatusCode);
        var missingProblem = await missingAckResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal("BOT_NOTIFICATION_NOT_FOUND", missingProblem?.Extensions["code"]?.ToString());
    }

    [Fact]
    public async Task OutboxClaim_RespectsEmptyQueue_BatchLimit_DisabledAndCancelled_AndLeaseExpiration()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = CreateConfiguredFactory(
            maxAttempts: 5,
            leaseSeconds: 60,
            maxBatchSize: 2,
            retryBaseSeconds: 10,
            retryMaxSeconds: 60);

        using var botClient = CreateBotClient(configuredFactory);

        // Пустая очередь -> 200 OK с пустым items (X-NetScope-Bot-User-Id НЕ требуется)
        var emptyClaimResp = await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 10 });
        Assert.Equal(HttpStatusCode.OK, emptyClaimResp.StatusCode);
        var emptyClaim = await emptyClaimResp.Content.ReadFromJsonAsync<ClaimBotNotificationsResponseDto>(JsonOptions);
        Assert.NotNull(emptyClaim);
        Assert.Empty(emptyClaim.Items);

        using var tempClient = configuredFactory.CreateClient();
        var (enabledUserId, _) = await RegisterAndAuthenticateAsync(tempClient, "outbox_enabled_user");
        var (disabledUserId, _) = await RegisterAndAuthenticateAsync(tempClient, "outbox_disabled_user");

        var enabledAccount = await SeedBotAccountAsync(configuredFactory, enabledUserId, 111001L, 222001L, "enabled_bot", isNotificationsEnabled: true);
        var disabledAccount = await SeedBotAccountAsync(configuredFactory, disabledUserId, 111002L, 222002L, "disabled_bot", isNotificationsEnabled: false);

        var now = DateTime.UtcNow;
        int n1Id;
        int n2Id;
        int n3Id;
        int disabledNotifId;
        int cancelledNotifId;
        int expiredProcessingId;
        Guid staleExpiredToken = Guid.NewGuid();

        using (var scope = configuredFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var n1 = new BotNotification
            {
                UserId = enabledUserId,
                BotAccountId = enabledAccount.Id,
                NotificationType = BotNotificationType.AnalysisCompleted,
                Payload = "{\"analysisId\":101,\"status\":\"Completed\"}",
                Status = BotNotificationStatus.Pending,
                CreatedAt = now.AddMinutes(-10),
                NextAttemptAt = now.AddMinutes(-5)
            };
            var n2 = new BotNotification
            {
                UserId = enabledUserId,
                BotAccountId = enabledAccount.Id,
                NotificationType = BotNotificationType.AnalysisFailed,
                Payload = "{\"analysisId\":102,\"status\":\"Failed\"}",
                Status = BotNotificationStatus.Pending,
                CreatedAt = now.AddMinutes(-9),
                NextAttemptAt = now.AddMinutes(-4)
            };
            var n3 = new BotNotification
            {
                UserId = enabledUserId,
                BotAccountId = enabledAccount.Id,
                NotificationType = BotNotificationType.AnalysisCompleted,
                Payload = "{\"analysisId\":103,\"status\":\"Completed\"}",
                Status = BotNotificationStatus.Pending,
                CreatedAt = now.AddMinutes(-8),
                NextAttemptAt = now.AddMinutes(-3)
            };
            var futureNotif = new BotNotification
            {
                UserId = enabledUserId,
                BotAccountId = enabledAccount.Id,
                NotificationType = BotNotificationType.AnalysisCompleted,
                Payload = "{\"analysisId\":104}",
                Status = BotNotificationStatus.Pending,
                CreatedAt = now.AddMinutes(-7),
                NextAttemptAt = now.AddMinutes(10)
            };
            var cancelledNotif = new BotNotification
            {
                UserId = enabledUserId,
                BotAccountId = enabledAccount.Id,
                NotificationType = BotNotificationType.AnalysisCompleted,
                Payload = "{\"analysisId\":105}",
                Status = BotNotificationStatus.Cancelled,
                CreatedAt = now.AddMinutes(-6),
                NextAttemptAt = now.AddMinutes(-2)
            };
            var disabledNotif = new BotNotification
            {
                UserId = disabledUserId,
                BotAccountId = disabledAccount.Id,
                NotificationType = BotNotificationType.AnalysisCompleted,
                Payload = "{\"analysisId\":106}",
                Status = BotNotificationStatus.Pending,
                CreatedAt = now.AddMinutes(-5),
                NextAttemptAt = now.AddMinutes(-1)
            };
            var expiredProcessing = new BotNotification
            {
                UserId = enabledUserId,
                BotAccountId = enabledAccount.Id,
                NotificationType = BotNotificationType.AnalysisCompleted,
                Payload = "{\"analysisId\":107}",
                Status = BotNotificationStatus.Processing,
                CreatedAt = now.AddMinutes(-4),
                NextAttemptAt = now.AddMinutes(-2),
                LockedUntil = now.AddSeconds(-30),
                ClaimToken = staleExpiredToken
            };

            db.BotNotifications.AddRange(n1, n2, n3, futureNotif, cancelledNotif, disabledNotif, expiredProcessing);
            await db.SaveChangesAsync();

            n1Id = n1.Id;
            n2Id = n2.Id;
            n3Id = n3.Id;
            cancelledNotifId = cancelledNotif.Id;
            disabledNotifId = disabledNotif.Id;
            expiredProcessingId = expiredProcessing.Id;
        }

        // 1. Запрос batchSize = 50, но серверный лимит maxBatchSize = 2 -> вернутся только n1 и n2
        var firstClaimResp = await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 50 });
        Assert.Equal(HttpStatusCode.OK, firstClaimResp.StatusCode);
        var firstClaim = await firstClaimResp.Content.ReadFromJsonAsync<ClaimBotNotificationsResponseDto>(JsonOptions);
        Assert.NotNull(firstClaim);
        Assert.Equal(2, firstClaim.Items.Count);
        Assert.Equal([n1Id, n2Id], firstClaim.Items.Select(i => i.Id).ToArray());
        Assert.NotEqual(firstClaim.Items[0].ClaimToken, firstClaim.Items[1].ClaimToken);
        Assert.All(firstClaim.Items, item =>
        {
            Assert.Equal(111001L, item.BotUserId);
            Assert.Equal(222001L, item.BotChatId);
            Assert.True(item.LockedUntil > now);
        });
        Assert.Equal(101, firstClaim.Items[0].Payload.GetProperty("analysisId").GetInt32());

        // 2. Повторный claim забирает n3 и просроченное expiredProcessing (с новым ClaimToken), НЕ затрагивает активные n1/n2, disabled и cancelled
        var secondClaimResp = await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 10 });
        Assert.Equal(HttpStatusCode.OK, secondClaimResp.StatusCode);
        var secondClaim = await secondClaimResp.Content.ReadFromJsonAsync<ClaimBotNotificationsResponseDto>(JsonOptions);
        Assert.NotNull(secondClaim);
        Assert.Equal(2, secondClaim.Items.Count);
        Assert.Equal([n3Id, expiredProcessingId], secondClaim.Items.Select(i => i.Id).ToArray());

        var reclaimedItem = secondClaim.Items.Single(i => i.Id == expiredProcessingId);
        Assert.NotEqual(staleExpiredToken, reclaimedItem.ClaimToken);

        // 3. Старый токен просроченной аренды не позволяет подтвердить перехваченную запись -> 409 Conflict
        var staleAckResp = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/notifications/{expiredProcessingId}/ack",
            new { claimToken = staleExpiredToken });
        Assert.Equal(HttpStatusCode.Conflict, staleAckResp.StatusCode);
        var staleProblem = await staleAckResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal("BOT_NOTIFICATION_CLAIM_CONFLICT", staleProblem?.Extensions["code"]?.ToString());

        // Новый токен подтверждает успешно -> 204
        var validAckResp = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/notifications/{expiredProcessingId}/ack",
            new { claimToken = reclaimedItem.ClaimToken });
        Assert.Equal(HttpStatusCode.NoContent, validAckResp.StatusCode);

        // 4. Активные аренды n1/n2 и disabled/cancelled/future не выдаются третьим claim
        var thirdClaimResp = await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 10 });
        var thirdClaim = await thirdClaimResp.Content.ReadFromJsonAsync<ClaimBotNotificationsResponseDto>(JsonOptions);
        Assert.NotNull(thirdClaim);
        Assert.Empty(thirdClaim.Items);

        // В БД cancelled и disabled остались нетронутыми
        using (var verifyScope = configuredFactory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var disabledEntity = await db.BotNotifications.AsNoTracking().SingleAsync(n => n.Id == disabledNotifId);
            var cancelledEntity = await db.BotNotifications.AsNoTracking().SingleAsync(n => n.Id == cancelledNotifId);
            Assert.Equal(BotNotificationStatus.Pending, disabledEntity.Status);
            Assert.Equal(BotNotificationStatus.Cancelled, cancelledEntity.Status);
        }
    }

    [Fact]
    public async Task OutboxConcurrentClaim_SkipLockedPreventsDoubleClaimAcrossParallelWorkers()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = CreateConfiguredFactory(maxBatchSize: 5);
        using var tempClient = configuredFactory.CreateClient();
        var (userId, _) = await RegisterAndAuthenticateAsync(tempClient, "outbox_concurrency_user");
        var account = await SeedBotAccountAsync(configuredFactory, userId, 333001L, 444001L, "concurrent_bot");

        const int totalNotifications = 20;
        var expectedIds = new HashSet<int>();

        using (var scope = configuredFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;

            for (var i = 0; i < totalNotifications; i++)
            {
                db.BotNotifications.Add(new BotNotification
                {
                    UserId = userId,
                    BotAccountId = account.Id,
                    NotificationType = BotNotificationType.AnalysisCompleted,
                    Payload = $"{{\"seq\":{i}}}",
                    Status = BotNotificationStatus.Pending,
                    CreatedAt = now.AddSeconds(i - totalNotifications),
                    NextAttemptAt = now.AddSeconds(i - totalNotifications)
                });
            }

            await db.SaveChangesAsync();
            foreach (var n in await db.BotNotifications.AsNoTracking().ToListAsync())
            {
                expectedIds.Add(n.Id);
            }
        }

        var claimedIds = new ConcurrentBag<int>();

        var workerTasks = Enumerable.Range(0, 6).Select(async _ =>
        {
            using var workerClient = CreateBotClient(configuredFactory);
            while (true)
            {
                var resp = await workerClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 3 });
                resp.EnsureSuccessStatusCode();
                var batch = await resp.Content.ReadFromJsonAsync<ClaimBotNotificationsResponseDto>(JsonOptions);
                if (batch is null || batch.Items.Count == 0)
                {
                    break;
                }

                foreach (var item in batch.Items)
                {
                    claimedIds.Add(item.Id);
                }
            }
        });

        await Task.WhenAll(workerTasks);

        Assert.Equal(totalNotifications, claimedIds.Count);
        Assert.Equal(expectedIds.Count, claimedIds.Distinct().Count());
        Assert.True(expectedIds.SetEquals(claimedIds));
    }

    [Fact]
    public async Task OutboxAckAndRetry_EnforceClaimToken_ExponentialBackoff_AndMaxAttemptsExhaustion()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = CreateConfiguredFactory(
            maxAttempts: 3,
            leaseSeconds: 60,
            maxBatchSize: 10,
            retryBaseSeconds: 2,
            retryMaxSeconds: 10);

        using var tempClient = configuredFactory.CreateClient();
        var (userId, _) = await RegisterAndAuthenticateAsync(tempClient, "outbox_retry_user");
        var account = await SeedBotAccountAsync(configuredFactory, userId, 555001L, 666001L, "retry_bot");

        int ackNotifId;
        int retryNotifId;

        using (var scope = configuredFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;

            var ackNotif = new BotNotification
            {
                UserId = userId,
                BotAccountId = account.Id,
                NotificationType = BotNotificationType.AnalysisCompleted,
                Payload = "{\"analysisId\":201}",
                Status = BotNotificationStatus.Pending,
                CreatedAt = now.AddMinutes(-5),
                NextAttemptAt = now.AddMinutes(-1)
            };
            var retryNotif = new BotNotification
            {
                UserId = userId,
                BotAccountId = account.Id,
                NotificationType = BotNotificationType.AnalysisFailed,
                Payload = "{\"analysisId\":202}",
                Status = BotNotificationStatus.Pending,
                CreatedAt = now.AddMinutes(-4),
                NextAttemptAt = now.AddMinutes(-1)
            };
            db.BotNotifications.AddRange(ackNotif, retryNotif);
            await db.SaveChangesAsync();

            ackNotifId = ackNotif.Id;
            retryNotifId = retryNotif.Id;
        }

        using var botClient = CreateBotClient(configuredFactory);

        // Захват обеих записей
        var claimResp = await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 10 });
        var claim = await claimResp.Content.ReadFromJsonAsync<ClaimBotNotificationsResponseDto>(JsonOptions);
        Assert.NotNull(claim);
        Assert.Equal(2, claim.Items.Count);

        var ackItem = claim.Items.Single(i => i.Id == ackNotifId);
        var retryItem = claim.Items.Single(i => i.Id == retryNotifId);

        // Неправильный ClaimToken отклоняется без изменения состояния -> 409 Conflict
        var wrongAckResp = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/notifications/{ackNotifId}/ack",
            new { claimToken = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Conflict, wrongAckResp.StatusCode);

        var wrongRetryResp = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/notifications/{retryNotifId}/retry",
            new { claimToken = Guid.NewGuid(), error = "wrong token" });
        Assert.Equal(HttpStatusCode.Conflict, wrongRetryResp.StatusCode);

        // Успешный ACK -> 204, статус Sent, токен и аренда очищены
        var ackResp = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/notifications/{ackNotifId}/ack",
            new { claimToken = ackItem.ClaimToken });
        Assert.Equal(HttpStatusCode.NoContent, ackResp.StatusCode);

        // Повторный ACK тем же токеном -> 409 Conflict
        var repeatedAckResp = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/notifications/{ackNotifId}/ack",
            new { claimToken = ackItem.ClaimToken });
        Assert.Equal(HttpStatusCode.Conflict, repeatedAckResp.StatusCode);

        // Retry попытка 1 (передаём чужой/секретный токен в error — проверяем санитизацию и игнорирование произвольного nextAttemptAt)
        var beforeRetry1 = DateTime.UtcNow;
        var retry1Resp = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/notifications/{retryNotifId}/retry",
            new
            {
                claimToken = retryItem.ClaimToken,
                error = "HTTP 502 from https://api.telegram.org/bot123456:AAFakeBotSecretTokenValue1234/sendMessage",
                nextAttemptAt = DateTime.UtcNow.AddDays(-5)
            });
        Assert.Equal(HttpStatusCode.NoContent, retry1Resp.StatusCode);

        // Старый токен после Retry отклонён -> 409 Conflict
        var reusedRetryResp = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/notifications/{retryNotifId}/retry",
            new { claimToken = retryItem.ClaimToken, error = "duplicate" });
        Assert.Equal(HttpStatusCode.Conflict, reusedRetryResp.StatusCode);

        DateTime attempt1NextAt;
        using (var scope = configuredFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var ackEntity = await db.BotNotifications.SingleAsync(n => n.Id == ackNotifId);
            Assert.Equal(BotNotificationStatus.Sent, ackEntity.Status);
            Assert.NotNull(ackEntity.SentAt);
            Assert.Null(ackEntity.ClaimToken);
            Assert.Null(ackEntity.LockedUntil);

            var retryEntity = await db.BotNotifications.SingleAsync(n => n.Id == retryNotifId);
            Assert.Equal(BotNotificationStatus.Pending, retryEntity.Status);
            Assert.Equal(1, retryEntity.Attempts);
            Assert.Null(retryEntity.ClaimToken);
            Assert.Null(retryEntity.LockedUntil);
            Assert.DoesNotContain("AAFakeBotSecretTokenValue1234", retryEntity.LastError, StringComparison.Ordinal);
            Assert.Contains("bot[REDACTED]", retryEntity.LastError, StringComparison.Ordinal);

            // Экспоненциальная задержка для попытки 1: base = 2s
            attempt1NextAt = retryEntity.NextAttemptAt;
            var delay1 = attempt1NextAt - beforeRetry1;
            Assert.True(delay1 >= TimeSpan.FromSeconds(1.5) && delay1 <= TimeSpan.FromSeconds(10),
                $"Expected ~2s delay after attempt 1, actual {delay1.TotalSeconds}s.");

            // Сдвигаем NextAttemptAt в прошлое, чтобы сразу проверить попытку 2 без ожидания sleep
            retryEntity.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
            await db.SaveChangesAsync();
        }

        // Повторный claim + Retry попытка 2 -> задержка 2 * 2^(2-1) = 4s
        var claim2 = await (await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 5 }))
            .Content.ReadFromJsonAsync<ClaimBotNotificationsResponseDto>(JsonOptions);
        var item2 = Assert.Single(claim2!.Items);
        Assert.Equal(1, item2.Attempts);

        var beforeRetry2 = DateTime.UtcNow;
        Assert.Equal(HttpStatusCode.NoContent, (await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/notifications/{retryNotifId}/retry",
            new { claimToken = item2.ClaimToken, error = "Gateway timeout" })).StatusCode);

        using (var scope = configuredFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var retryEntity = await db.BotNotifications.SingleAsync(n => n.Id == retryNotifId);
            Assert.Equal(BotNotificationStatus.Pending, retryEntity.Status);
            Assert.Equal(2, retryEntity.Attempts);

            var delay2 = retryEntity.NextAttemptAt - beforeRetry2;
            Assert.True(delay2 >= TimeSpan.FromSeconds(3.5) && delay2 <= TimeSpan.FromSeconds(15),
                $"Expected ~4s exponential delay after attempt 2, actual {delay2.TotalSeconds}s.");

            retryEntity.NextAttemptAt = DateTime.UtcNow.AddSeconds(-1);
            await db.SaveChangesAsync();
        }

        // Попытка 3 (исчерпание лимита MaxAttempts = 3) -> терминальный Failed
        var claim3 = await (await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 5 }))
            .Content.ReadFromJsonAsync<ClaimBotNotificationsResponseDto>(JsonOptions);
        var item3 = Assert.Single(claim3!.Items);
        Assert.Equal(2, item3.Attempts);

        Assert.Equal(HttpStatusCode.NoContent, (await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/notifications/{retryNotifId}/retry",
            new { claimToken = item3.ClaimToken, error = "Permanent delivery failure" })).StatusCode);

        using (var scope = configuredFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var failedEntity = await db.BotNotifications.SingleAsync(n => n.Id == retryNotifId);
            Assert.Equal(BotNotificationStatus.Failed, failedEntity.Status);
            Assert.Equal(3, failedEntity.Attempts);
            Assert.Null(failedEntity.ClaimToken);
            Assert.Null(failedEntity.LockedUntil);
            Assert.Equal("Permanent delivery failure", failedEntity.LastError);
        }

        // Failed больше не выдаётся при claim
        var finalClaim = await (await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 5 }))
            .Content.ReadFromJsonAsync<ClaimBotNotificationsResponseDto>(JsonOptions);
        Assert.Empty(finalClaim!.Items);
    }

    [Fact]
    public async Task OutboxUnlinkAndRelinkToNewChat_CancelsInFlightAndPreventsOldNotificationDeliveryToNewChat()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = CreateConfiguredFactory();
        using var userClient = configuredFactory.CreateClient();
        var (userId, userJwt) = await RegisterAndAuthenticateAsync(userClient, "outbox_relink_user");
        userClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userJwt);

        const long oldBotUserId = 800101L;
        const long oldChatId = 900101L;
        const long newBotUserId = 800202L;
        const long newChatId = 900202L;

        var oldAccount = await SeedBotAccountAsync(configuredFactory, userId, oldBotUserId, oldChatId, "old_bot");

        int inFlightNotifId;
        int queuedOldNotifId;

        using (var scope = configuredFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;

            var inFlight = new BotNotification
            {
                UserId = userId,
                BotAccountId = oldAccount.Id,
                NotificationType = BotNotificationType.AnalysisCompleted,
                Payload = "{\"analysisId\":301}",
                Status = BotNotificationStatus.Pending,
                CreatedAt = now.AddMinutes(-2),
                NextAttemptAt = now.AddMinutes(-1)
            };
            db.BotNotifications.Add(inFlight);
            await db.SaveChangesAsync();
            inFlightNotifId = inFlight.Id;
        }

        using var botClient = CreateBotClient(configuredFactory);

        // Bot захватывает уведомление для oldAccount
        var claimBeforeUnlink = await (await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 5 }))
            .Content.ReadFromJsonAsync<ClaimBotNotificationsResponseDto>(JsonOptions);
        var inFlightItem = Assert.Single(claimBeforeUnlink!.Items);
        Assert.Equal(oldChatId, inFlightItem.BotChatId);

        // В это же время пользователь создаёт еще одно уведомление для oldAccount (Pending) и выполняет Unlink
        using (var scope = configuredFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;
            var queuedOld = new BotNotification
            {
                UserId = userId,
                BotAccountId = oldAccount.Id,
                NotificationType = BotNotificationType.AnalysisFailed,
                Payload = "{\"analysisId\":302}",
                Status = BotNotificationStatus.Pending,
                CreatedAt = now,
                NextAttemptAt = now.AddMinutes(-1)
            };
            db.BotNotifications.Add(queuedOld);
            await db.SaveChangesAsync();
            queuedOldNotifId = queuedOld.Id;
        }

        var unlinkResp = await userClient.DeleteAsync("/api/auth/me/bot");
        Assert.Equal(HttpStatusCode.NoContent, unlinkResp.StatusCode);

        // ACK и Retry для отменённого inFlight должны вернуть 409 Conflict и сохранить Cancelled
        var ackAfterUnlink = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/notifications/{inFlightNotifId}/ack",
            new { claimToken = inFlightItem.ClaimToken });
        Assert.Equal(HttpStatusCode.Conflict, ackAfterUnlink.StatusCode);

        var retryAfterUnlink = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/notifications/{inFlightNotifId}/retry",
            new { claimToken = inFlightItem.ClaimToken, error = "late fail" });
        Assert.Equal(HttpStatusCode.Conflict, retryAfterUnlink.StatusCode);

        // Пользователь привязывает НОВЫЙ Bot-аккаунт с другим BotUserId и BotChatId
        var linkTokenDto = await (await userClient.PostAsync("/api/auth/me/bot/link-token", content: null))
            .Content.ReadFromJsonAsync<BotLinkTokenResponseDto>(JsonOptions);
        using (var scope = configuredFactory.Services.CreateScope())
        {
            var botService = scope.ServiceProvider.GetRequiredService<BotIntegrationService>();
            await botService.RedeemLinkTokenAsync(linkTokenDto!.Token, newBotUserId, newChatId, "new_bot");
        }

        // Старые уведомления НЕ должны быть захвачены для нового чата
        var claimAfterRelink = await (await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 10 }))
            .Content.ReadFromJsonAsync<ClaimBotNotificationsResponseDto>(JsonOptions);
        Assert.Empty(claimAfterRelink!.Items);

        // А новое уведомление, созданное для нового BotAccountId, доставляется именно в newChatId
        using (var scope = configuredFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var newAccount = await db.BotAccounts.AsNoTracking().SingleAsync(a => a.UserId == userId);
            Assert.NotEqual(oldAccount.Id, newAccount.Id);

            db.BotNotifications.Add(new BotNotification
            {
                UserId = userId,
                BotAccountId = newAccount.Id,
                NotificationType = BotNotificationType.AnalysisCompleted,
                Payload = "{\"analysisId\":303}",
                Status = BotNotificationStatus.Pending,
                CreatedAt = DateTime.UtcNow,
                NextAttemptAt = DateTime.UtcNow.AddSeconds(-1)
            });
            await db.SaveChangesAsync();

            var old1 = await db.BotNotifications.AsNoTracking().SingleAsync(n => n.Id == inFlightNotifId);
            var old2 = await db.BotNotifications.AsNoTracking().SingleAsync(n => n.Id == queuedOldNotifId);
            Assert.Equal(BotNotificationStatus.Cancelled, old1.Status);
            Assert.Null(old1.BotAccountId);
            Assert.Null(old1.ClaimToken);
            Assert.Equal(BotNotificationStatus.Cancelled, old2.Status);
            Assert.Null(old2.BotAccountId);
        }

        var claimNew = await (await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 10 }))
            .Content.ReadFromJsonAsync<ClaimBotNotificationsResponseDto>(JsonOptions);
        var newItem = Assert.Single(claimNew!.Items);
        Assert.Equal(newBotUserId, newItem.BotUserId);
        Assert.Equal(newChatId, newItem.BotChatId);
        Assert.Equal(303, newItem.Payload.GetProperty("analysisId").GetInt32());
    }

    [Fact]
    public async Task OutboxConcurrentClaimAndUnlink_NeverClaimsCancelledOrDeletedBinding()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = CreateConfiguredFactory();
        using var userClient = configuredFactory.CreateClient();
        var (userId, userJwt) = await RegisterAndAuthenticateAsync(userClient, "outbox_race_user");
        userClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userJwt);

        var account = await SeedBotAccountAsync(configuredFactory, userId, 777001L, 888001L, "race_bot");

        using (var scope = configuredFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;

            for (var i = 0; i < 15; i++)
            {
                db.BotNotifications.Add(new BotNotification
                {
                    UserId = userId,
                    BotAccountId = account.Id,
                    NotificationType = BotNotificationType.AnalysisCompleted,
                    Payload = $"{{\"raceIndex\":{i}}}",
                    Status = BotNotificationStatus.Pending,
                    CreatedAt = now.AddMinutes(-5),
                    NextAttemptAt = now.AddMinutes(-1)
                });
            }

            await db.SaveChangesAsync();
        }

        var claimedIdsDuringRace = new ConcurrentBag<int>();

        var claimTask = Task.Run(async () =>
        {
            using var botClient = CreateBotClient(configuredFactory);
            for (var round = 0; round < 5; round++)
            {
                var resp = await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 3 });
                resp.EnsureSuccessStatusCode();
                var batch = await resp.Content.ReadFromJsonAsync<ClaimBotNotificationsResponseDto>(JsonOptions);
                if (batch is null || batch.Items.Count == 0)
                {
                    break;
                }

                foreach (var item in batch.Items)
                {
                    claimedIdsDuringRace.Add(item.Id);
                }
            }
        });

        var unlinkTask = Task.Run(async () =>
        {
            var resp = await userClient.DeleteAsync("/api/auth/me/bot");
            Assert.Equal(HttpStatusCode.NoContent, resp.StatusCode);
        });

        await Task.WhenAll(claimTask, unlinkTask);

        // После завершения Unlink ВСЕ уведомления этого пользователя должны быть Cancelled,
        // а новый Claim после Unlink не должен возвращать ни одной записи.
        using (var botClient = CreateBotClient(configuredFactory))
        {
            var afterUnlinkClaim = await (await botClient.PostAsJsonAsync("/api/integrations/bot/notifications/claim", new { batchSize = 10 }))
                .Content.ReadFromJsonAsync<ClaimBotNotificationsResponseDto>(JsonOptions);
            Assert.Empty(afterUnlinkClaim!.Items);
        }

        using var verifyScope = configuredFactory.Services.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var allNotifications = await verifyDb.BotNotifications.AsNoTracking().Where(n => n.UserId == userId).ToListAsync();
        Assert.Equal(15, allNotifications.Count);
        Assert.All(allNotifications, n =>
        {
            Assert.Equal(BotNotificationStatus.Cancelled, n.Status);
            Assert.Null(n.BotAccountId);
            Assert.Null(n.ClaimToken);
            Assert.Null(n.LockedUntil);
        });

        // Любая ранее захваченная запись больше не может быть подтверждена
        using var ackClient = CreateBotClient(configuredFactory);
        foreach (var claimedId in claimedIdsDuringRace.Distinct())
        {
            var ackResp = await ackClient.PostAsJsonAsync(
                $"/api/integrations/bot/notifications/{claimedId}/ack",
                new { claimToken = Guid.NewGuid() });
            Assert.Equal(HttpStatusCode.Conflict, ackResp.StatusCode);
        }
    }

    private WebApplicationFactory<Program> CreateConfiguredFactory(
        int maxAttempts = 5,
        int leaseSeconds = 60,
        int maxBatchSize = 50,
        int retryBaseSeconds = 10,
        int retryMaxSeconds = 900)
    {
        return _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(BotApiKeyAuthenticationDefaults.ConfigurationKeyPath, ConfiguredBotApiKey);
            builder.UseSetting("Bot:NotificationMaxAttempts", maxAttempts.ToString());
            builder.UseSetting("Bot:NotificationLeaseSeconds", leaseSeconds.ToString());
            builder.UseSetting("Bot:NotificationMaxBatchSize", maxBatchSize.ToString());
            builder.UseSetting("Bot:NotificationRetryBaseSeconds", retryBaseSeconds.ToString());
            builder.UseSetting("Bot:NotificationRetryMaxSeconds", retryMaxSeconds.ToString());
        });
    }

    private static HttpClient CreateBotClient(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(BotApiKeyAuthenticationDefaults.HeaderName, ConfiguredBotApiKey);
        return client;
    }

    private static async Task<BotAccount> SeedBotAccountAsync(
        WebApplicationFactory<Program> factory,
        int userId,
        long botUserId,
        long botChatId,
        string botUsername,
        bool isNotificationsEnabled = true)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var account = new BotAccount
        {
            UserId = userId,
            BotUserId = botUserId,
            BotChatId = botChatId,
            BotUsername = botUsername,
            IsNotificationsEnabled = isNotificationsEnabled,
            LinkedAt = DateTime.UtcNow,
            LastInteractionAt = DateTime.UtcNow
        };
        db.BotAccounts.Add(account);
        await db.SaveChangesAsync();

        return account;
    }

    private async Task<(int UserId, string Token)> RegisterAndAuthenticateAsync(HttpClient client, string username)
    {
        var registerResp = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = username,
            Password = "Password123!"
        });
        registerResp.EnsureSuccessStatusCode();

        var auth = await registerResp.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);
        Assert.NotNull(auth);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Username == username);

        return (user.Id, auth.AccessToken);
    }
}
