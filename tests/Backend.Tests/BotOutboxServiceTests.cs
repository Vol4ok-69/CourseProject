using NetScope.Backend.Application.Configuration;
using NetScope.Backend.Application.Exceptions;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Enums;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace NetScope.Backend.Tests;

public sealed class BotOutboxServiceTests
{
    [Fact]
    public void BotOptions_ValidateAndNormalize_ValidatesOutboxSettingsAndRejectsInvalidBounds()
    {
        var defaults = BotOptions.ValidateAndNormalize(null, null);
        Assert.Equal(5, defaults.NotificationMaxAttempts);
        Assert.Equal(60, defaults.NotificationLeaseSeconds);
        Assert.Equal(50, defaults.NotificationMaxBatchSize);
        Assert.Equal(10, defaults.NotificationRetryBaseSeconds);
        Assert.Equal(900, defaults.NotificationRetryMaxSeconds);

        var custom = BotOptions.ValidateAndNormalize(5, "NetScopeBot", 8, 45, 25, 15, 600);
        Assert.Equal(8, custom.NotificationMaxAttempts);
        Assert.Equal(45, custom.NotificationLeaseSeconds);
        Assert.Equal(25, custom.NotificationMaxBatchSize);
        Assert.Equal(15, custom.NotificationRetryBaseSeconds);
        Assert.Equal(600, custom.NotificationRetryMaxSeconds);

        Assert.Throws<InvalidOperationException>(() => BotOptions.ValidateAndNormalize(5, null, notificationMaxAttempts: 0));
        Assert.Throws<InvalidOperationException>(() => BotOptions.ValidateAndNormalize(5, null, notificationMaxAttempts: 101));
        Assert.Throws<InvalidOperationException>(() => BotOptions.ValidateAndNormalize(5, null, notificationLeaseSeconds: 0));
        Assert.Throws<InvalidOperationException>(() => BotOptions.ValidateAndNormalize(5, null, notificationMaxBatchSize: 0));
        Assert.Throws<InvalidOperationException>(() => BotOptions.ValidateAndNormalize(5, null, notificationRetryBaseSeconds: 0));
        Assert.Throws<InvalidOperationException>(() => BotOptions.ValidateAndNormalize(5, null, notificationRetryBaseSeconds: 30, notificationRetryMaxSeconds: 20));
    }

    [Fact]
    public void CalculateRetryDelay_FollowsExponentialBackoffAndRespectsUpperBound()
    {
        var repoMock = new Mock<IBotNotificationRepository>();
        var options = BotOptions.ValidateAndNormalize(
            5,
            null,
            notificationMaxAttempts: 6,
            notificationLeaseSeconds: 60,
            notificationMaxBatchSize: 50,
            notificationRetryBaseSeconds: 10,
            notificationRetryMaxSeconds: 50);

        var service = new BotOutboxService(repoMock.Object, options);

        Assert.Equal(TimeSpan.FromSeconds(10), service.CalculateRetryDelay(1));
        Assert.Equal(TimeSpan.FromSeconds(20), service.CalculateRetryDelay(2));
        Assert.Equal(TimeSpan.FromSeconds(40), service.CalculateRetryDelay(3));
        Assert.Equal(TimeSpan.FromSeconds(50), service.CalculateRetryDelay(4));
        Assert.Equal(TimeSpan.FromSeconds(50), service.CalculateRetryDelay(5));
    }

    [Fact]
    public void SanitizeError_RedactsSecretsStackTracesAndLongMessages()
    {
        Assert.Null(BotOutboxService.SanitizeError(null));
        Assert.Null(BotOutboxService.SanitizeError("   "));

        var tgUrlError = BotOutboxService.SanitizeError("HTTP 502 from https://api.telegram.org/bot1234567:AAFakeTelegramSecretTokenValue123/sendMessage");
        Assert.DoesNotContain("AAFakeTelegramSecretTokenValue123", tgUrlError, StringComparison.Ordinal);
        Assert.Contains("bot[REDACTED]", tgUrlError, StringComparison.Ordinal);

        var headerSecretError = BotOutboxService.SanitizeError("Failed request with X-NetScope-Bot-Key: super-secret-key");
        Assert.DoesNotContain("super-secret-key", headerSecretError, StringComparison.Ordinal);

        var stackTraceError = BotOutboxService.SanitizeError("Timeout sending message\n   at Bot.Client.SendAsync() in C:\\src\\Bot\\Program.cs:line 42");
        Assert.Equal("Timeout sending message", stackTraceError);

        var veryLong = new string('x', 800);
        var truncated = BotOutboxService.SanitizeError(veryLong);
        Assert.NotNull(truncated);
        Assert.Equal(500, truncated.Length);
    }

    [Fact]
    public async Task ClaimBatchAsync_ClampsBatchSize_GeneratesUniqueTokens_AndDoesNotLogClaimToken()
    {
        var repoMock = new Mock<IBotNotificationRepository>();
        var options = BotOptions.ValidateAndNormalize(5, null, notificationMaxAttempts: 5, notificationLeaseSeconds: 30, notificationMaxBatchSize: 10);
        var logger = new CaptureLogger<BotOutboxService>();
        var fakeTime = new FakeTimeProvider(new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.Zero));

        var capturedBatchSize = 0;
        Guid capturedToken = Guid.Empty;

        repoMock.Setup(r => r.ClaimBatchAsync(
                It.IsAny<int>(),
                5,
                TimeSpan.FromSeconds(30),
                fakeTime.GetUtcNow().UtcDateTime,
                It.IsAny<Func<Guid>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((int bs, int _, TimeSpan _, DateTime now, Func<Guid> tokenFactory, CancellationToken _) =>
            {
                capturedBatchSize = bs;
                capturedToken = tokenFactory();
                return
                [
                    new ClaimedBotNotificationRecord(
                        101,
                        7,
                        12,
                        555001L,
                        666001L,
                        BotNotificationType.AnalysisCompleted,
                        "{\"analysisId\":42,\"status\":\"Completed\"}",
                        capturedToken,
                        0,
                        now.AddMinutes(-1),
                        now.AddSeconds(30))
                ];
            });

        var service = new BotOutboxService(repoMock.Object, options, logger, fakeTime);
        var response = await service.ClaimBatchAsync(500);

        Assert.Equal(10, capturedBatchSize);
        var item = Assert.Single(response.Items);
        Assert.Equal(101, item.Id);
        Assert.Equal(capturedToken, item.ClaimToken);
        Assert.NotEqual(Guid.Empty, item.ClaimToken);
        Assert.Equal(42, item.Payload.GetProperty("analysisId").GetInt32());
        Assert.All(logger.Messages, message => Assert.DoesNotContain(capturedToken.ToString(), message, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task AcknowledgeAndRetry_MapNotFoundAndConflictToBotIntegrationException()
    {
        var repoMock = new Mock<IBotNotificationRepository>();
        var options = BotOptions.ValidateAndNormalize(5, null);
        var claimToken = Guid.NewGuid();

        repoMock.Setup(r => r.AcknowledgeAsync(1, claimToken, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BotNotificationUpdateResult.NotFound);
        repoMock.Setup(r => r.AcknowledgeAsync(2, claimToken, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BotNotificationUpdateResult.Conflict);
        repoMock.Setup(r => r.RetryAsync(3, claimToken, 5, It.IsAny<Func<int, DateTime>>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BotNotificationRetryResult(BotNotificationUpdateResult.Conflict, BotNotificationStatus.Cancelled, 0, null, 1));

        var service = new BotOutboxService(repoMock.Object, options);

        var ackNotFoundEx = await Assert.ThrowsAsync<BotIntegrationException>(() => service.AcknowledgeAsync(1, claimToken));
        Assert.Equal(BotIntegrationErrorKind.BotNotificationNotFound, ackNotFoundEx.Kind);

        var ackConflictEx = await Assert.ThrowsAsync<BotIntegrationException>(() => service.AcknowledgeAsync(2, claimToken));
        Assert.Equal(BotIntegrationErrorKind.BotNotificationClaimConflict, ackConflictEx.Kind);

        var retryConflictEx = await Assert.ThrowsAsync<BotIntegrationException>(() => service.RetryAsync(3, claimToken, "err"));
        Assert.Equal(BotIntegrationErrorKind.BotNotificationClaimConflict, retryConflictEx.Kind);
    }

    private sealed class FakeTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private readonly DateTimeOffset _utcNow = initialUtc;
        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private sealed class CaptureLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Messages.Add(formatter(state, exception));
        }
    }
}
