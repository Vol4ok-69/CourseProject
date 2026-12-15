using NetScope.Backend.Application.Configuration;
using NetScope.Backend.Application.Exceptions;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Infrastructure.Data;
using NetScope.Backend.Infrastructure.Repository;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace NetScope.Backend.Tests;

public sealed class BotAccessServiceTests
{
    [Fact]
    public async Task ResolveUserContextAsync_ExistingBinding_ResolvesActualUserAndRole()
    {
        var botAccountRepo = new Mock<IBotAccountRepository>();
        var userRepo = new Mock<IUserRepository>();

        botAccountRepo.Setup(r => r.GetByBotUserIdAsync(9001L, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BotAccount
            {
                Id = 15,
                UserId = 42,
                BotUserId = 9001L,
                BotChatId = 8001L,
                IsNotificationsEnabled = true
            });

        userRepo.Setup(r => r.GetByIdAsync(42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                Id = 42,
                Username = "alice",
                RoleId = 1,
                Role = new Role { Id = 1, Name = "Admin" }
            });

        var service = new BotAccessService(botAccountRepo.Object, userRepo.Object);

        var context = await service.ResolveUserContextAsync(9001L);

        Assert.Equal(42, context.UserId);
        Assert.Equal("alice", context.Username);
        Assert.Equal(1, context.RoleId);
        Assert.Equal("Admin", context.RoleName);
        Assert.True(context.IsAdmin);
        Assert.Equal(15, context.BotAccountId);
        Assert.Equal(9001L, context.BotUserId);
        Assert.Equal(8001L, context.BotChatId);
        Assert.True(context.IsNotificationsEnabled);
    }

    [Fact]
    public async Task ResolveUserContextAsync_UnknownBotUserId_ThrowsBotAccountNotFound_WithoutCallingUserRepo()
    {
        var botAccountRepo = new Mock<IBotAccountRepository>();
        var userRepo = new Mock<IUserRepository>();

        botAccountRepo.Setup(r => r.GetByBotUserIdAsync(99999L, It.IsAny<CancellationToken>()))
            .ReturnsAsync((BotAccount?)null);

        var service = new BotAccessService(botAccountRepo.Object, userRepo.Object);

        var ex = await Assert.ThrowsAsync<BotIntegrationException>(() => service.ResolveUserContextAsync(99999L));

        Assert.Equal(BotIntegrationErrorKind.BotAccountNotFound, ex.Kind);
        Assert.DoesNotContain("User", ex.Message, StringComparison.OrdinalIgnoreCase);
        userRepo.Verify(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ResolveUserContextAsync_NonPositiveBotUserId_ThrowsArgumentOutOfRange(long invalidBotUserId)
    {
        var service = new BotAccessService(
            new Mock<IBotAccountRepository>().Object,
            new Mock<IUserRepository>().Object);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.ResolveUserContextAsync(invalidBotUserId));
    }

    [Fact]
    public void BotAccessService_HasNoMethodAcceptingArbitraryUserId()
    {
        var publicMethods = typeof(BotAccessService)
            .GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly);

        foreach (var method in publicMethods)
        {
            Assert.DoesNotContain(
                method.GetParameters(),
                p => string.Equals(p.Name, "userId", StringComparison.OrdinalIgnoreCase));
        }
    }
}

public sealed class PostgreSqlBotAccessServiceTests : IClassFixture<Integration.PostgreSqlFixture>
{
    private readonly Integration.PostgreSqlFixture _fixture;

    public PostgreSqlBotAccessServiceTests(Integration.PostgreSqlFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task ResolveUserContextAsync_ChecksActualBindingEveryTime_AndReflectsUnlinkAndRebind()
    {
        await _fixture.ResetDatabaseAsync();

        int user1Id;
        int user2Id;
        await using (var seedCtx = CreateContext())
        {
            var user1 = new User { Username = "bot_access_u1", PasswordHash = "h", RoleId = 2 };
            var user2 = new User { Username = "bot_access_u2", PasswordHash = "h", RoleId = 1 };
            seedCtx.Users.AddRange(user1, user2);
            await seedCtx.SaveChangesAsync();
            user1Id = user1.Id;
            user2Id = user2.Id;
        }

        const long BotUserId = 777123L;

        // 1. Привязываем к user1
        await using (var ctx = CreateContext())
        {
            var integrationService = CreateIntegrationService(ctx);
            var token = (await integrationService.CreateLinkTokenAsync(user1Id)).Token;
            await integrationService.RedeemLinkTokenAsync(token, BotUserId, 888123L, "u1_bot");
        }

        // 2. Разрешение возвращает user1
        await using (var ctx = CreateContext())
        {
            var resolved = await CreateAccessService(ctx).ResolveUserContextAsync(BotUserId);
            Assert.Equal(user1Id, resolved.UserId);
            Assert.False(resolved.IsAdmin);
        }

        // 3. После отвязки доступ отклонён
        await using (var ctx = CreateContext())
        {
            await CreateIntegrationService(ctx).UnlinkAsync(user1Id);
        }

        await using (var ctx = CreateContext())
        {
            var ex = await Assert.ThrowsAsync<BotIntegrationException>(() =>
                CreateAccessService(ctx).ResolveUserContextAsync(BotUserId));
            Assert.Equal(BotIntegrationErrorKind.BotAccountNotFound, ex.Kind);
        }

        // 4. Привязываем тот же BotUserId к user2 (Admin) -> разрешение возвращает user2
        await using (var ctx = CreateContext())
        {
            var integrationService = CreateIntegrationService(ctx);
            var token = (await integrationService.CreateLinkTokenAsync(user2Id)).Token;
            await integrationService.RedeemLinkTokenAsync(token, BotUserId, 888999L, "u2_bot");
        }

        await using (var ctx = CreateContext())
        {
            var resolved = await CreateAccessService(ctx).ResolveUserContextAsync(BotUserId);
            Assert.Equal(user2Id, resolved.UserId);
            Assert.True(resolved.IsAdmin);
            Assert.Equal(888999L, resolved.BotChatId);
        }
    }

    private AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_fixture.ConnectionString)
            .Options;

        return new AppDbContext(options);
    }

    private static BotAccessService CreateAccessService(AppDbContext context) =>
        new(new BotAccountRepository(context), new UserRepository(context));

    private static BotIntegrationService CreateIntegrationService(AppDbContext context) =>
        new(
            new UserRepository(context),
            new BotAccountRepository(context),
            new BotLinkTokenRepository(context),
            new BotNotificationRepository(context),
            BotOptions.ValidateAndNormalize(5, "NetScopeBot"));
}
