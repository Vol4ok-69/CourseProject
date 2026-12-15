using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NetScope.Bot.Api;
using NetScope.Bot.Api.Contracts;
using NetScope.Bot.Configuration;
using NetScope.Bot.Outbox;
using NetScope.Bot.Telegram;
using Telegram.Bot.Types.ReplyMarkups;

namespace NetScope.Bot.Tests;

public sealed class BotOutboxWorkerTests
{
    [Fact]
    public void NotificationPayloadParser_ParsesCompletedAndFailedPayloads_AndRejectsInvalidOrUnknown()
    {
        var completedItem = new ClaimedBotNotificationDto
        {
            Id = 1,
            NotificationType = BotNotificationType.AnalysisCompleted,
            ClaimToken = Guid.NewGuid(),
            BotChatId = 100,
            Payload = JsonDocument.Parse("""
                {
                  "schemaVersion": 1,
                  "analysisId": 42,
                  "commitId": 9,
                  "commitHash": "0123456789abcdef",
                  "projectId": 7,
                  "projectName": "NetScope",
                  "status": "Completed",
                  "completedAt": "2026-12-13T10:00:00Z",
                  "summary": { "totalFindings": 3, "criticalCount": 1, "errorCount": 1, "warningCount": 1, "infoCount": 0 }
                }
                """).RootElement.Clone()
        };

        var completed = NotificationPayloadParser.Parse(completedItem);
        Assert.True(completed.IsSuccess);
        var formattedCompleted = NotificationMessageFormatter.Format(completed.Notification!);
        Assert.Contains("завершён", formattedCompleted, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Critical: 1", formattedCompleted, StringComparison.Ordinal);

        var replyMarkup = NotificationMessageFormatter.BuildReplyMarkup(completed.Notification!);
        var callbackValues = replyMarkup.InlineKeyboard
            .SelectMany(row => row)
            .Select(btn => btn.CallbackData)
            .ToList();
        Assert.Contains("anl:7:42", callbackValues);
        Assert.Contains("run:7", callbackValues);
        Assert.Contains("proj:7", callbackValues);

        var failedItem = new ClaimedBotNotificationDto
        {
            Id = 2,
            NotificationType = BotNotificationType.AnalysisFailed,
            ClaimToken = Guid.NewGuid(),
            BotChatId = 100,
            Payload = JsonDocument.Parse("""
                {
                  "schemaVersion": 1,
                  "analysisId": 43,
                  "projectId": 7,
                  "projectName": "NetScope",
                  "status": "Failed",
                  "errorMessage": "Ошибка клонирования репозитория."
                }
                """).RootElement.Clone()
        };

        var failed = NotificationPayloadParser.Parse(failedItem);
        Assert.True(failed.IsSuccess);
        Assert.Contains("Ошибка клонирования", NotificationMessageFormatter.Format(failed.Notification!), StringComparison.Ordinal);

        var unknownVersion = new ClaimedBotNotificationDto
        {
            Id = 3,
            NotificationType = BotNotificationType.AnalysisCompleted,
            ClaimToken = Guid.NewGuid(),
            Payload = JsonDocument.Parse("""{"schemaVersion": 99}""").RootElement.Clone()
        };
        Assert.False(NotificationPayloadParser.Parse(unknownVersion).IsSuccess);

        var unknownType = new ClaimedBotNotificationDto
        {
            Id = 4,
            NotificationType = (BotNotificationType)999,
            ClaimToken = Guid.NewGuid(),
            Payload = JsonDocument.Parse("""{"schemaVersion": 1}""").RootElement.Clone()
        };
        Assert.False(NotificationPayloadParser.Parse(unknownType).IsSuccess);

        var malformedPayload = new ClaimedBotNotificationDto
        {
            Id = 5,
            NotificationType = BotNotificationType.AnalysisCompleted,
            ClaimToken = Guid.NewGuid(),
            Payload = "{not-json"
        };
        Assert.False(NotificationPayloadParser.Parse(malformedPayload).IsSuccess);
    }

    [Fact]
    public async Task ProcessBatchAsync_AcksSent_RetriesFailedAndInvalid_AndContinuesProcessingBatch()
    {
        var tokenOk = Guid.NewGuid();
        var tokenSendFail = Guid.NewGuid();
        var tokenBadPayload = Guid.NewGuid();

        var backendMock = new Mock<INetScopeBackendClient>();
        var senderMock = new Mock<ITelegramMessageSender>();

        backendMock.Setup(c => c.ClaimNotificationsAsync(20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<ClaimBotNotificationsResponseDto>.Success(new ClaimBotNotificationsResponseDto
            {
                Items =
                [
                    new ClaimedBotNotificationDto
                    {
                        Id = 10,
                        NotificationType = BotNotificationType.AnalysisCompleted,
                        ClaimToken = tokenOk,
                        BotChatId = 1001,
                        Payload = JsonDocument.Parse("""{"schemaVersion":1,"analysisId":1,"projectId":2,"projectName":"P1","status":"Completed"}""").RootElement.Clone()
                    },
                    new ClaimedBotNotificationDto
                    {
                        Id = 11,
                        NotificationType = BotNotificationType.AnalysisCompleted,
                        ClaimToken = tokenSendFail,
                        BotChatId = 1002,
                        Payload = JsonDocument.Parse("""{"schemaVersion":1,"analysisId":2,"projectId":2,"projectName":"P2","status":"Completed"}""").RootElement.Clone()
                    },
                    new ClaimedBotNotificationDto
                    {
                        Id = 12,
                        NotificationType = BotNotificationType.AnalysisFailed,
                        ClaimToken = tokenBadPayload,
                        BotChatId = 1003,
                        Payload = JsonDocument.Parse("""{"schemaVersion":2}""").RootElement.Clone()
                    }
                ]
            }));

        backendMock.Setup(c => c.AckNotificationAsync(10, tokenOk, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult.Success());
        backendMock.Setup(c => c.RetryNotificationAsync(11, tokenSendFail, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult.Success());
        backendMock.Setup(c => c.RetryNotificationAsync(12, tokenBadPayload, It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult.Success());

        senderMock.Setup(s => s.SendMessageAsync(1001, It.IsAny<string>(), It.IsNotNull<InlineKeyboardMarkup>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        senderMock.Setup(s => s.SendMessageAsync(1002, It.IsAny<string>(), It.IsNotNull<InlineKeyboardMarkup>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Telegram 503"));

        var options = BotClientOptions.CreateAndValidate("123:test-token", "http://localhost:5000", "svc-key");
        var worker = new BotOutboxWorker(backendMock.Object, senderMock.Object, options, NullLogger<BotOutboxWorker>.Instance);

        var processed = await worker.ProcessBatchAsync();

        Assert.Equal(3, processed);
        backendMock.Verify(c => c.AckNotificationAsync(10, tokenOk, It.IsAny<CancellationToken>()), Times.Once);
        backendMock.Verify(c => c.RetryNotificationAsync(11, tokenSendFail, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        backendMock.Verify(c => c.RetryNotificationAsync(12, tokenBadPayload, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        backendMock.Verify(c => c.AckNotificationAsync(11, It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
        backendMock.Verify(c => c.AckNotificationAsync(12, It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
