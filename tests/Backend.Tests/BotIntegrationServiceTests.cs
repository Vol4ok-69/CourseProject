using Application.Configuration;
using Application.Exceptions;
using Application.Interfaces.Repositories;
using Application.Services;
using Domain.Entities;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace Backend.Tests;

public sealed class BotIntegrationServiceTests
{
    [Fact]
    public void BotOptions_ValidateAndNormalize_ValidatesLifetimeAndUsername()
    {
        var defaults = BotOptions.ValidateAndNormalize(null, null);
        Assert.Equal(5, defaults.LinkTokenLifetimeMinutes);
        Assert.Null(defaults.Username);

        var normalized = BotOptions.ValidateAndNormalize(10, "  @NetScope_Bot  ");
        Assert.Equal(10, normalized.LinkTokenLifetimeMinutes);
        Assert.Equal("NetScope_Bot", normalized.Username);

        Assert.Throws<InvalidOperationException>(() => BotOptions.ValidateAndNormalize(0, null));
        Assert.Throws<InvalidOperationException>(() => BotOptions.ValidateAndNormalize(1441, null));
        Assert.Throws<InvalidOperationException>(() => BotOptions.ValidateAndNormalize(5, "invalid/bot?name"));
    }

    [Fact]
    public async Task CreateLinkTokenAsync_GeneratesBase64UrlToken_StoresOnlyHash_AndNeverLogsPlaintext()
    {
        var userRepo = new Mock<IUserRepository>();
        var botAccountRepo = new Mock<IBotAccountRepository>();
        var tokenRepo = new Mock<IBotLinkTokenRepository>();
        var notificationRepo = new Mock<IBotNotificationRepository>();
        var tx = new Mock<IBotIntegrationTransaction>();
        var logger = new TestLogger<BotIntegrationService>();

        var now = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);

        userRepo.Setup(r => r.GetByIdAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Id = 7, Username = "u7", PasswordHash = "h", RoleId = 2 });
        botAccountRepo.Setup(r => r.BeginUserSyncTransactionAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tx.Object);
        tokenRepo.Setup(r => r.RevokeActiveByUserIdAsync(7, now.UtcDateTime, It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);

        BotLinkToken? savedToken = null;
        tokenRepo.Setup(r => r.AddAsync(It.IsAny<BotLinkToken>(), It.IsAny<CancellationToken>()))
            .Callback<BotLinkToken, CancellationToken>((t, _) =>
            {
                t.Id = 55;
                savedToken = t;
            })
            .Returns(Task.CompletedTask);

        var options = BotOptions.ValidateAndNormalize(5, "NetScopeBot");
        var service = new BotIntegrationService(
            userRepo.Object,
            botAccountRepo.Object,
            tokenRepo.Object,
            notificationRepo.Object,
            options,
            logger,
            timeProvider);

        var result = await service.CreateLinkTokenAsync(7);

        Assert.False(string.IsNullOrWhiteSpace(result.Token));
        Assert.DoesNotContain('+', result.Token);
        Assert.DoesNotContain('/', result.Token);
        Assert.DoesNotContain('=', result.Token);
        Assert.True(result.Token.Length >= 43);
        Assert.Equal(now.UtcDateTime.AddMinutes(5), result.ExpiresAt);
        Assert.Equal($"https://t.me/NetScopeBot?start={result.Token}", result.DeepLink);

        Assert.NotNull(savedToken);
        Assert.Equal(7, savedToken.UserId);
        Assert.Equal(BotIntegrationService.ComputeTokenHash(result.Token), savedToken.TokenHash);
        Assert.NotEqual(result.Token, savedToken.TokenHash);
        Assert.Equal(now.UtcDateTime, savedToken.CreatedAt);
        Assert.Equal(now.UtcDateTime.AddMinutes(5), savedToken.ExpiresAt);

        tokenRepo.Verify(r => r.RevokeActiveByUserIdAsync(7, now.UtcDateTime, It.IsAny<CancellationToken>()), Times.Once);
        tx.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);

        Assert.All(logger.Messages, msg =>
        {
            Assert.DoesNotContain(result.Token, msg, StringComparison.Ordinal);
            Assert.DoesNotContain(savedToken.TokenHash, msg, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task CreateLinkTokenAsync_WhenBotUsernameNotConfigured_ReturnsNullDeepLink()
    {
        var userRepo = new Mock<IUserRepository>();
        var botAccountRepo = new Mock<IBotAccountRepository>();
        var tokenRepo = new Mock<IBotLinkTokenRepository>();
        var notificationRepo = new Mock<IBotNotificationRepository>();
        var tx = new Mock<IBotIntegrationTransaction>();

        userRepo.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User { Id = 1, Username = "u1", PasswordHash = "h", RoleId = 2 });
        botAccountRepo.Setup(r => r.BeginUserSyncTransactionAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(tx.Object);

        var service = new BotIntegrationService(
            userRepo.Object,
            botAccountRepo.Object,
            tokenRepo.Object,
            notificationRepo.Object,
            BotOptions.ValidateAndNormalize(5, null));

        var result = await service.CreateLinkTokenAsync(1);

        Assert.False(string.IsNullOrWhiteSpace(result.Token));
        Assert.Null(result.DeepLink);
    }

    [Fact]
    public async Task RedeemLinkTokenAsync_ExpiredRevokedOrConsumed_ThrowsExpectedBotIntegrationException()
    {
        var now = new DateTimeOffset(2026, 12, 13, 10, 10, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);

        const string rawToken = "sample-raw-token-value";
        var hash = BotIntegrationService.ComputeTokenHash(rawToken);

        foreach (var (tokenEntity, expectedKind) in new (BotLinkToken Token, BotIntegrationErrorKind Kind)[]
        {
            (new BotLinkToken { Id = 1, UserId = 1, TokenHash = hash, CreatedAt = now.UtcDateTime.AddMinutes(-10), ExpiresAt = now.UtcDateTime.AddMinutes(-1) }, BotIntegrationErrorKind.LinkTokenExpired),
            (new BotLinkToken { Id = 2, UserId = 1, TokenHash = hash, CreatedAt = now.UtcDateTime.AddMinutes(-2), ExpiresAt = now.UtcDateTime.AddMinutes(3), RevokedAt = now.UtcDateTime.AddMinutes(-1) }, BotIntegrationErrorKind.LinkTokenRevoked),
            (new BotLinkToken { Id = 3, UserId = 1, TokenHash = hash, CreatedAt = now.UtcDateTime.AddMinutes(-2), ExpiresAt = now.UtcDateTime.AddMinutes(3), ConsumedAt = now.UtcDateTime.AddMinutes(-1) }, BotIntegrationErrorKind.LinkTokenAlreadyUsed)
        })
        {
            var userRepo = new Mock<IUserRepository>();
            var botAccountRepo = new Mock<IBotAccountRepository>();
            var tokenRepo = new Mock<IBotLinkTokenRepository>();
            var notificationRepo = new Mock<IBotNotificationRepository>();
            var tx = new Mock<IBotIntegrationTransaction>();

            botAccountRepo.Setup(r => r.BeginLinkRedemptionTransactionAsync(1, 1001L, It.IsAny<CancellationToken>()))
                .ReturnsAsync(tx.Object);
            tokenRepo.Setup(r => r.GetByTokenHashAsync(hash, It.IsAny<CancellationToken>()))
                .ReturnsAsync(tokenEntity);
            tokenRepo.Setup(r => r.GetByTokenHashForUpdateAsync(hash, It.IsAny<CancellationToken>()))
                .ReturnsAsync(tokenEntity);

            var service = new BotIntegrationService(
                userRepo.Object,
                botAccountRepo.Object,
                tokenRepo.Object,
                notificationRepo.Object,
                new BotOptions(),
                timeProvider: timeProvider);

            var ex = await Assert.ThrowsAsync<BotIntegrationException>(() =>
                service.RedeemLinkTokenAsync(rawToken, 1001L, 2001L, "tester"));

            Assert.Equal(expectedKind, ex.Kind);
            tx.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class TestLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
        }
    }
}
