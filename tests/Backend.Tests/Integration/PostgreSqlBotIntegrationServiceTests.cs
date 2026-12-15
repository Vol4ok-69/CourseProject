using NetScope.Backend.Application.Configuration;
using NetScope.Backend.Application.Exceptions;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using NetScope.Backend.Infrastructure.Repository;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace NetScope.Backend.Tests.Integration;

public sealed class PostgreSqlBotIntegrationServiceTests : IClassFixture<PostgreSqlFixture>
{
    private readonly PostgreSqlFixture _fixture;

    public PostgreSqlBotIntegrationServiceTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task CreateLinkToken_RevokesPreviousActiveTokens_AndStoresOnlyHash()
    {
        await _fixture.ResetDatabaseAsync();

        await using var seedCtx = CreateContext();
        var user = await SeedUserAsync(seedCtx, "svc_token_owner");

        var now = new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
        var clock = new MutableTimeProvider(now);

        await using var ctx1 = CreateContext();
        var service1 = CreateService(ctx1, clock);
        var first = await service1.CreateLinkTokenAsync(user.Id);

        clock.Advance(TimeSpan.FromMinutes(1));

        await using var ctx2 = CreateContext();
        var service2 = CreateService(ctx2, clock);
        var second = await service2.CreateLinkTokenAsync(user.Id);

        Assert.NotEqual(first.Token, second.Token);

        await using var verifyCtx = CreateContext();
        var tokens = await verifyCtx.BotLinkTokens.AsNoTracking()
            .Where(t => t.UserId == user.Id)
            .OrderBy(t => t.Id)
            .ToListAsync();

        Assert.Equal(2, tokens.Count);
        Assert.NotNull(tokens[0].RevokedAt);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, tokens[0].RevokedAt);
        Assert.Null(tokens[1].RevokedAt);
        Assert.Equal(BotIntegrationService.ComputeTokenHash(first.Token), tokens[0].TokenHash);
        Assert.Equal(BotIntegrationService.ComputeTokenHash(second.Token), tokens[1].TokenHash);

        // Отозванный первый токен нельзя погасить
        await using var redeemCtx = CreateContext();
        var redeemService = CreateService(redeemCtx, clock);
        var ex = await Assert.ThrowsAsync<BotIntegrationException>(() =>
            redeemService.RedeemLinkTokenAsync(first.Token, 50001L, 60001L, "user_bot"));
        Assert.Equal(BotIntegrationErrorKind.LinkTokenRevoked, ex.Kind);
    }

    [Fact]
    public async Task RedeemLinkToken_Success_IdempotentSameBotUser_AndConflictCases()
    {
        await _fixture.ResetDatabaseAsync();

        await using var seedCtx = CreateContext();
        var user1 = await SeedUserAsync(seedCtx, "link_user_1");
        var user2 = await SeedUserAsync(seedCtx, "link_user_2");

        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 13, 13, 0, 0, TimeSpan.Zero));

        // 1. Успешное погашение и привязка user1 -> botUser 7001
        string token1;
        await using (var ctx = CreateContext())
        {
            token1 = (await CreateService(ctx, clock).CreateLinkTokenAsync(user1.Id)).Token;
        }

        await using (var ctx = CreateContext())
        {
            var status = await CreateService(ctx, clock).RedeemLinkTokenAsync(token1, 7001L, 8001L, "first_name");
            Assert.True(status.IsLinked);
            Assert.Equal("first_name", status.BotUsername);
            Assert.True(status.IsNotificationsEnabled);
        }

        // 2. Повторное использование того же токена запрещено
        await using (var ctx = CreateContext())
        {
            var reuseEx = await Assert.ThrowsAsync<BotIntegrationException>(() =>
                CreateService(ctx, clock).RedeemLinkTokenAsync(token1, 7001L, 8001L, "first_name"));
            Assert.Equal(BotIntegrationErrorKind.LinkTokenAlreadyUsed, reuseEx.Kind);
        }

        // 3. Повторная привязка того же BotUserId (7001) к тому же пользователю по новому токену идемпотентна
        string token2;
        await using (var ctx = CreateContext())
        {
            token2 = (await CreateService(ctx, clock).CreateLinkTokenAsync(user1.Id)).Token;
        }

        clock.Advance(TimeSpan.FromSeconds(30));

        await using (var ctx = CreateContext())
        {
            var status = await CreateService(ctx, clock).RedeemLinkTokenAsync(token2, 7001L, 8002L, "updated_name");
            Assert.True(status.IsLinked);
            Assert.Equal("updated_name", status.BotUsername);
        }

        await using (var checkCtx = CreateContext())
        {
            var account = await checkCtx.BotAccounts.AsNoTracking().SingleAsync(a => a.UserId == user1.Id);
            Assert.Equal(8002L, account.BotChatId);
            Assert.Equal("updated_name", account.BotUsername);
        }

        // 4. Попытка привязать другой BotUserId (7002) к уже связанному user1 -> конфликт UserAlreadyLinked
        string token3;
        await using (var ctx = CreateContext())
        {
            token3 = (await CreateService(ctx, clock).CreateLinkTokenAsync(user1.Id)).Token;
        }

        await using (var ctx = CreateContext())
        {
            var conflictEx = await Assert.ThrowsAsync<BotIntegrationException>(() =>
                CreateService(ctx, clock).RedeemLinkTokenAsync(token3, 7002L, 8003L, "another_bot"));
            Assert.Equal(BotIntegrationErrorKind.UserAlreadyLinked, conflictEx.Kind);
        }

        // 5. Попытка привязать BotUserId=7001 к другому пользователю user2 -> конфликт BotUserAlreadyLinked
        string tokenForUser2;
        await using (var ctx = CreateContext())
        {
            tokenForUser2 = (await CreateService(ctx, clock).CreateLinkTokenAsync(user2.Id)).Token;
        }

        await using (var ctx = CreateContext())
        {
            var conflictEx = await Assert.ThrowsAsync<BotIntegrationException>(() =>
                CreateService(ctx, clock).RedeemLinkTokenAsync(tokenForUser2, 7001L, 8004L, "stolen_bot"));
            Assert.Equal(BotIntegrationErrorKind.BotUserAlreadyLinked, conflictEx.Kind);
        }
    }

    [Fact]
    public async Task RedeemLinkToken_ConcurrentRedemptionOfSingleToken_OnlyOneSucceeds()
    {
        await _fixture.ResetDatabaseAsync();

        await using var seedCtx = CreateContext();
        var user = await SeedUserAsync(seedCtx, "concurrent_token_user");

        string rawToken;
        await using (var ctx = CreateContext())
        {
            rawToken = (await CreateService(ctx).CreateLinkTokenAsync(user.Id)).Token;
        }

        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<Exception?> AttemptRedeemAsync(long botUserId, long botChatId)
        {
            await startGate.Task;
            await using var ctx = CreateContext();
            try
            {
                await CreateService(ctx).RedeemLinkTokenAsync(rawToken, botUserId, botChatId, $"bot_{botUserId}");
                return null;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }

        var task1 = AttemptRedeemAsync(91001L, 92001L);
        var task2 = AttemptRedeemAsync(91002L, 92002L);
        var task3 = AttemptRedeemAsync(91003L, 92003L);

        startGate.SetResult();

        var results = await Task.WhenAll(task1, task2, task3);

        var successes = results.Count(r => r is null);
        var usedErrors = results.OfType<BotIntegrationException>().Count(e => e.Kind == BotIntegrationErrorKind.LinkTokenAlreadyUsed);

        Assert.Equal(1, successes);
        Assert.Equal(2, usedErrors);

        await using var verifyCtx = CreateContext();
        var accounts = await verifyCtx.BotAccounts.AsNoTracking().Where(a => a.UserId == user.Id).ToListAsync();
        Assert.Single(accounts);
    }

    [Fact]
    public async Task UpdateNotifications_And_Unlink_RevokesTokens_CancelsPendingAndProcessing_PreservesHistory()
    {
        await _fixture.ResetDatabaseAsync();

        await using var seedCtx = CreateContext();
        var user = await SeedUserAsync(seedCtx, "unlink_user");

        await using (var ctx = CreateContext())
        {
            var svc = CreateService(ctx);
            var token = (await svc.CreateLinkTokenAsync(user.Id)).Token;
            await svc.RedeemLinkTokenAsync(token, 55001L, 66001L, "unlink_bot");
        }

        // Отключаем уведомления
        await using (var ctx = CreateContext())
        {
            var updated = await CreateService(ctx).UpdateNotificationsAsync(user.Id, isEnabled: false);
            Assert.True(updated.IsLinked);
            Assert.False(updated.IsNotificationsEnabled);
        }

        // Создаём активный неиспользованный токен и уведомления разных статусов
        await using (var ctx = CreateContext())
        {
            var svc = CreateService(ctx);
            await svc.CreateLinkTokenAsync(user.Id);

            var account = await ctx.BotAccounts.SingleAsync(a => a.UserId == user.Id);
            var now = DateTime.UtcNow;

            ctx.BotNotifications.AddRange(
                new BotNotification
                {
                    UserId = user.Id,
                    BotAccountId = account.Id,
                    NotificationType = BotNotificationType.AnalysisCompleted,
                    Payload = "{\"analysisId\":1}",
                    Status = BotNotificationStatus.Pending,
                    CreatedAt = now,
                    NextAttemptAt = now
                },
                new BotNotification
                {
                    UserId = user.Id,
                    BotAccountId = account.Id,
                    NotificationType = BotNotificationType.AnalysisFailed,
                    Payload = "{\"analysisId\":2}",
                    Status = BotNotificationStatus.Processing,
                    CreatedAt = now,
                    NextAttemptAt = now,
                    LockedUntil = now.AddMinutes(1),
                    ClaimToken = Guid.NewGuid()
                },
                new BotNotification
                {
                    UserId = user.Id,
                    BotAccountId = account.Id,
                    NotificationType = BotNotificationType.AnalysisCompleted,
                    Payload = "{\"analysisId\":3}",
                    Status = BotNotificationStatus.Sent,
                    CreatedAt = now.AddMinutes(-5),
                    NextAttemptAt = now.AddMinutes(-5),
                    SentAt = now.AddMinutes(-4)
                });
            await ctx.SaveChangesAsync();
        }

        // Выполняем отвязку
        await using (var ctx = CreateContext())
        {
            await CreateService(ctx).UnlinkAsync(user.Id);
        }

        await using var verifyCtx = CreateContext();
        Assert.False(await verifyCtx.BotAccounts.AnyAsync(a => a.UserId == user.Id));

        var tokens = await verifyCtx.BotLinkTokens.AsNoTracking().Where(t => t.UserId == user.Id).ToListAsync();
        Assert.All(tokens, t => Assert.True(t.ConsumedAt.HasValue || t.RevokedAt.HasValue));

        var notifications = await verifyCtx.BotNotifications.AsNoTracking()
            .Where(n => n.UserId == user.Id)
            .OrderBy(n => n.Id)
            .ToListAsync();

        Assert.Equal(3, notifications.Count);

        // Pending -> Cancelled, ClaimToken/LockedUntil null, BotAccountId null (ON DELETE SET NULL)
        Assert.Equal(BotNotificationStatus.Cancelled, notifications[0].Status);
        Assert.Null(notifications[0].ClaimToken);
        Assert.Null(notifications[0].LockedUntil);
        Assert.Null(notifications[0].BotAccountId);

        // Processing -> Cancelled, ClaimToken/LockedUntil сброшены
        Assert.Equal(BotNotificationStatus.Cancelled, notifications[1].Status);
        Assert.Null(notifications[1].ClaimToken);
        Assert.Null(notifications[1].LockedUntil);
        Assert.Null(notifications[1].BotAccountId);

        // Sent -> история сохранена без изменения статуса
        Assert.Equal(BotNotificationStatus.Sent, notifications[2].Status);
        Assert.NotNull(notifications[2].SentAt);
        Assert.Null(notifications[2].BotAccountId);
    }

    private AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_fixture.ConnectionString)
            .Options;

        return new AppDbContext(options);
    }

    private static BotIntegrationService CreateService(AppDbContext context, TimeProvider? timeProvider = null)
    {
        return new BotIntegrationService(
            new UserRepository(context),
            new BotAccountRepository(context),
            new BotLinkTokenRepository(context),
            new BotNotificationRepository(context),
            BotOptions.ValidateAndNormalize(5, "NetScopeBot"),
            timeProvider: timeProvider);
    }

    private static async Task<User> SeedUserAsync(AppDbContext context, string username)
    {
        var user = new User
        {
            Username = username,
            PasswordHash = "hash",
            RoleId = 2
        };
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user;
    }

    private sealed class MutableTimeProvider(DateTimeOffset current) : TimeProvider
    {
        private DateTimeOffset _current = current;

        public void Advance(TimeSpan delta) => _current = _current.Add(delta);

        public override DateTimeOffset GetUtcNow() => _current;
    }
}
