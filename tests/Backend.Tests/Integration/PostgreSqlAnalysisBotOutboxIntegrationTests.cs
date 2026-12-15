using System.Text.Json;
using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Application.Configuration;
using NetScope.Backend.Application.Interfaces;
using NetScope.Backend.Application.Services;
using NetScope.Analyzers.DatabaseAnalyzer.Runner;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using NetScope.Backend.Infrastructure.Repository;
using NetScope.Backend.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace NetScope.Backend.Tests.Integration;

public sealed class PostgreSqlAnalysisBotOutboxIntegrationTests : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private readonly PostgreSqlFixture _fixture;
    private readonly string _storageRoot;
    private readonly WorkspaceFileLockProvider _fileLockProvider;

    public PostgreSqlAnalysisBotOutboxIntegrationTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
        _storageRoot = Path.Combine(Path.GetTempPath(), "test_analysis_bot_outbox_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_storageRoot);
        _fileLockProvider = new WorkspaceFileLockProvider(_storageRoot);
    }

    public Task InitializeAsync() => _fixture.ResetDatabaseAsync();

    public Task DisposeAsync()
    {
        try
        {
            if (Directory.Exists(_storageRoot))
            {
                Directory.Delete(_storageRoot, recursive: true);
            }
        }
        catch
        {
        }

        return Task.CompletedTask;
    }

    [Fact]
    public async Task ExecuteAnalysisAsync_CompletedTransition_CreatesOutboxNotificationAtomicallyAndIsClaimable()
    {
        var seeded = await SeedAnalysisAsync(AnalysisStatus.Running, Guid.NewGuid(), DateTime.UtcNow.AddMinutes(5), createBotAccount: true, notificationsEnabled: true);

        await using var context = CreateContext();
        var analysisRepo = new AnalysisRepository(context);
        var commitRepo = new CommitRepository(context);
        var leaseGuardProvider = new PostgreSqlAnalysisLeaseGuardProvider(_fixture.ConnectionString, _fileLockProvider);

        var sourceServiceMock = new Mock<IRepositorySourceService>();
        sourceServiceMock.Setup(s => s.DownloadAndExtractAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                seeded.Analysis.Id,
                seeded.Analysis.ExecutionToken!.Value,
                It.IsAny<string>(),
                It.IsAny<Application.Interfaces.IAnalysisLeaseGuard>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(_storageRoot);

        var credentialMock = new Mock<IGitHubCredentialService>();
        credentialMock.Setup(c => c.GetUserTokenAsync(seeded.User.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync("ghp_valid_test_token_1234567890");

        var analyzerMock = new Mock<IAnalyzer>();
        analyzerMock.Setup(a => a.Type).Returns(AnalyzerType.Security);
        analyzerMock.Setup(a => a.AnalyzeAsync(It.IsAny<AnalyzerContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new AnalyzerFinding { Rule = "SEC001", FilePath = "Program.cs", LineNumber = 10, Message = "Secret found", Severity = Severity.Critical },
                new AnalyzerFinding { Rule = "SEC003", FilePath = "Startup.cs", LineNumber = 22, Message = "CORS warning", Severity = Severity.Error }
            ]);

        var analysisService = new AnalysisService(
            analysisRepo,
            commitRepo,
            sourceServiceMock.Object,
            [analyzerMock.Object],
            credentialMock.Object,
            leaseGuardProvider);

        var succeeded = await analysisService.ExecuteAnalysisAsync(seeded.Analysis.Id, seeded.Analysis.ExecutionToken!.Value);
        Assert.True(succeeded);

        await using var verifyContext = CreateContext();
        var savedAnalysis = await verifyContext.Analyses.AsNoTracking().SingleAsync(a => a.Id == seeded.Analysis.Id);
        Assert.Equal(AnalysisStatus.Completed, savedAnalysis.Status);

        var notification = await verifyContext.BotNotifications.AsNoTracking().SingleAsync(n => n.UserId == seeded.User.Id);
        Assert.Equal(seeded.BotAccount!.Id, notification.BotAccountId);
        Assert.Equal(BotNotificationType.AnalysisCompleted, notification.NotificationType);
        Assert.Equal(BotNotificationStatus.Pending, notification.Status);
        Assert.Equal(0, notification.Attempts);
        Assert.Null(notification.ClaimToken);

        using (var payloadDoc = JsonDocument.Parse(notification.Payload))
        {
            var root = payloadDoc.RootElement;
            Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
            Assert.Equal(seeded.Analysis.Id, root.GetProperty("analysisId").GetInt32());
            Assert.Equal(seeded.Commit.Id, root.GetProperty("commitId").GetInt32());
            Assert.Equal(seeded.Commit.CommitHash, root.GetProperty("commitHash").GetString());
            Assert.Equal(seeded.Project.Id, root.GetProperty("projectId").GetInt32());
            Assert.Equal(seeded.Project.Name, root.GetProperty("projectName").GetString());
            Assert.Equal("Completed", root.GetProperty("status").GetString());

            var summary = root.GetProperty("summary");
            Assert.Equal(2, summary.GetProperty("totalFindings").GetInt32());
            Assert.Equal(1, summary.GetProperty("criticalCount").GetInt32());
            Assert.Equal(1, summary.GetProperty("errorCount").GetInt32());
            Assert.Equal(0, summary.GetProperty("warningCount").GetInt32());
            Assert.Equal(0, summary.GetProperty("infoCount").GetInt32());
        }

        // Проверяем немедленную доступность уведомления через BotOutboxService
        var outboxRepo = new BotNotificationRepository(verifyContext);
        var outboxService = new BotOutboxService(outboxRepo, BotOptions.ValidateAndNormalize(5, null));
        var claimed = await outboxService.ClaimBatchAsync(10);
        var item = Assert.Single(claimed.Items);
        Assert.Equal(notification.Id, item.Id);
        Assert.Equal(seeded.BotAccount.BotChatId, item.BotChatId);
        Assert.Equal(BotNotificationType.AnalysisCompleted, item.NotificationType);

        await outboxService.AcknowledgeAsync(item.Id, item.ClaimToken);
        var afterAck = await verifyContext.BotNotifications.AsNoTracking().SingleAsync(n => n.Id == notification.Id);
        Assert.Equal(BotNotificationStatus.Sent, afterAck.Status);
    }

    [Fact]
    public async Task AllFailedTransitions_FailAsync_TryFailStartupWithoutGuard_AndPoisonPill_CreateSanitizedAnalysisFailedNotification()
    {
        // 1. FailAsync через Execution path с секретами в тексте ошибки
        var failCase = await SeedAnalysisAsync(AnalysisStatus.Running, Guid.NewGuid(), DateTime.UtcNow.AddMinutes(5), createBotAccount: true, notificationsEnabled: true);
        var guardProvider = new PostgreSqlAnalysisLeaseGuardProvider(_fixture.ConnectionString, _fileLockProvider);

        await using (var context = CreateContext())
        {
            var repo = new AnalysisRepository(context);
            await using var guard = await guardProvider.AcquireGuardAsync(failCase.Analysis.Id, failCase.Analysis.ExecutionToken!.Value);
            Assert.NotNull(guard);
            Assert.True(guard.IsAcquired);

            var failed = await repo.FailAsync(
                failCase.Analysis.Id,
                failCase.Analysis.ExecutionToken!.Value,
                "Clone failed with PAT ghp_VerySecretTokenValue123 at C:\\Users\\admin\\repo\\file.cs",
                guard);
            Assert.True(failed);
        }

        // 2. TryFailStartupWithoutGuardAsync (сбой захвата lease guard до запуска)
        var startupCase = await SeedAnalysisAsync(AnalysisStatus.Running, Guid.NewGuid(), DateTime.UtcNow.AddMinutes(5), createBotAccount: true, notificationsEnabled: true);
        await using (var context = CreateContext())
        {
            var repo = new AnalysisRepository(context);
            var failedStartup = await repo.TryFailStartupWithoutGuardAsync(
                startupCase.Analysis.Id,
                startupCase.Analysis.ExecutionToken!.Value,
                "Не удалось получить охранную блокировку: Host=10.0.0.5;Password=secret");
            Assert.True(failedStartup);
        }

        // 3. TryAcquireNextPendingOrStaleAsync Poison Pill (истекшая аренда при исчерпанном AttemptCount >= MaxAttempts)
        var poisonCase = await SeedAnalysisAsync(
            AnalysisStatus.Running,
            Guid.NewGuid(),
            DateTime.UtcNow.AddMinutes(-5),
            createBotAccount: true,
            notificationsEnabled: true,
            attemptCount: 3,
            maxAttempts: 3);
        await using (var context = CreateContext())
        {
            var repo = new AnalysisRepository(context);
            var acquired = await repo.TryAcquireNextPendingOrStaleAsync(TimeSpan.FromMinutes(2));
            Assert.Null(acquired);
        }

        await using var verifyContext = CreateContext();

        foreach (var testCase in new[] { failCase, startupCase, poisonCase })
        {
            var analysis = await verifyContext.Analyses.AsNoTracking().SingleAsync(a => a.Id == testCase.Analysis.Id);
            Assert.Equal(AnalysisStatus.Failed, analysis.Status);

            var notification = await verifyContext.BotNotifications.AsNoTracking().SingleAsync(n => n.UserId == testCase.User.Id);
            Assert.Equal(testCase.BotAccount!.Id, notification.BotAccountId);
            Assert.Equal(BotNotificationType.AnalysisFailed, notification.NotificationType);
            Assert.Equal(BotNotificationStatus.Pending, notification.Status);

            using var doc = JsonDocument.Parse(notification.Payload);
            var root = doc.RootElement;
            Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
            Assert.Equal("Failed", root.GetProperty("status").GetString());
            Assert.Equal(testCase.Analysis.Id, root.GetProperty("analysisId").GetInt32());
            var payloadError = root.GetProperty("errorMessage").GetString();
            Assert.False(string.IsNullOrWhiteSpace(payloadError));
            Assert.DoesNotContain("ghp_VerySecretTokenValue123", payloadError, StringComparison.Ordinal);
            Assert.DoesNotContain("Password=secret", payloadError, StringComparison.Ordinal);
            Assert.DoesNotContain("10.0.0.5", payloadError, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AnalysisCompletion_WithoutBotAccountOrWithDisabledNotifications_CompletesWithoutOutboxRow()
    {
        var noBotCase = await SeedAnalysisAsync(AnalysisStatus.Running, Guid.NewGuid(), DateTime.UtcNow.AddMinutes(5), createBotAccount: false, notificationsEnabled: false);
        var disabledBotCase = await SeedAnalysisAsync(AnalysisStatus.Running, Guid.NewGuid(), DateTime.UtcNow.AddMinutes(5), createBotAccount: true, notificationsEnabled: false);
        var guardProvider = new PostgreSqlAnalysisLeaseGuardProvider(_fixture.ConnectionString, _fileLockProvider);

        await using (var context = CreateContext())
        {
            var repo = new AnalysisRepository(context);

            await using (var guard1 = await guardProvider.AcquireGuardAsync(noBotCase.Analysis.Id, noBotCase.Analysis.ExecutionToken!.Value))
            {
                Assert.True(await repo.CompleteAsync(noBotCase.Analysis.Id, noBotCase.Analysis.ExecutionToken!.Value, [], guard1!));
            }

            await using (var guard2 = await guardProvider.AcquireGuardAsync(disabledBotCase.Analysis.Id, disabledBotCase.Analysis.ExecutionToken!.Value))
            {
                Assert.True(await repo.FailAsync(disabledBotCase.Analysis.Id, disabledBotCase.Analysis.ExecutionToken!.Value, "Normal failure", guard2!));
            }
        }

        await using var verifyContext = CreateContext();
        Assert.Equal(AnalysisStatus.Completed, (await verifyContext.Analyses.AsNoTracking().SingleAsync(a => a.Id == noBotCase.Analysis.Id)).Status);
        Assert.Equal(AnalysisStatus.Failed, (await verifyContext.Analyses.AsNoTracking().SingleAsync(a => a.Id == disabledBotCase.Analysis.Id)).Status);
        Assert.Empty(await verifyContext.BotNotifications.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Idempotency_RetrySchedule_RerunAfterFailure_AndConcurrentComplete_ProduceExactNotifications()
    {
        var seeded = await SeedAnalysisAsync(AnalysisStatus.Running, Guid.NewGuid(), DateTime.UtcNow.AddMinutes(5), createBotAccount: true, notificationsEnabled: true);
        var guardProvider = new PostgreSqlAnalysisLeaseGuardProvider(_fixture.ConnectionString, _fileLockProvider);

        // 1. Временный повтор (ScheduleRetryAsync -> Pending) НЕ создаёт уведомление
        await using (var context = CreateContext())
        {
            var repo = new AnalysisRepository(context);
            await using var guard = await guardProvider.AcquireGuardAsync(seeded.Analysis.Id, seeded.Analysis.ExecutionToken!.Value);
            var scheduled = await repo.ScheduleRetryAsync(seeded.Analysis.Id, seeded.Analysis.ExecutionToken!.Value, DateTime.UtcNow.AddSeconds(-1), "Transient timeout", guard!);
            Assert.True(scheduled);
        }

        await using (var checkRetryCtx = CreateContext())
        {
            Assert.Empty(await checkRetryCtx.BotNotifications.AsNoTracking().ToListAsync());
        }

        // 2. Повторный захват задачи и конкурентное завершение CompleteAsync -> ровно 1 уведомление
        Analysis? reacquired;
        await using (var acquireCtx = CreateContext())
        {
            reacquired = await new AnalysisRepository(acquireCtx).TryAcquireNextPendingOrStaleAsync(TimeSpan.FromMinutes(2));
        }

        Assert.NotNull(reacquired);
        var activeToken = reacquired.ExecutionToken!.Value;

        var completionTasks = Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var ctx = CreateContext();
            var repo = new AnalysisRepository(ctx);
            await using var guard = await guardProvider.AcquireGuardAsync(reacquired.Id, activeToken);
            if (guard == null || !guard.IsAcquired)
            {
                return false;
            }

            return await repo.CompleteAsync(reacquired.Id, activeToken, [], guard);
        });

        var outcomes = await Task.WhenAll(completionTasks);
        Assert.Equal(1, outcomes.Count(x => x));

        // 3. Повторный CompleteAsync/FailAsync/UpdateAsync уже терминального анализа НЕ создаёт дубликат
        await using (var repeatCtx = CreateContext())
        {
            var repo = new AnalysisRepository(repeatCtx);
            await using var guard = await guardProvider.AcquireGuardAsync(reacquired.Id, activeToken);
            Assert.NotNull(guard);
            Assert.False(await repo.CompleteAsync(reacquired.Id, activeToken, [], guard));
            Assert.False(await repo.FailAsync(reacquired.Id, activeToken, "late fail", guard));

            var tracked = await repeatCtx.Analyses.SingleAsync(a => a.Id == reacquired.Id);
            tracked.ErrorMessage = null;
            await repo.UpdateAsync(tracked);
        }

        await using (var verifyCtx = CreateContext())
        {
            var notifications = await verifyCtx.BotNotifications.AsNoTracking().Where(n => n.UserId == seeded.User.Id).ToListAsync();
            Assert.Single(notifications);
        }

        // 4. Новый запуск анализа (новый Analysis.Id на том же коммите) создаёт новое уведомление при завершении
        int secondAnalysisId;
        var secondToken = Guid.NewGuid();
        await using (var secondCtx = CreateContext())
        {
            var second = new Analysis
            {
                CommitId = seeded.Commit.Id,
                Status = AnalysisStatus.Running,
                CreatedAt = DateTime.UtcNow,
                StartedAt = DateTime.UtcNow,
                LeaseExpiration = DateTime.UtcNow.AddMinutes(5),
                ExecutionToken = secondToken
            };
            secondCtx.Analyses.Add(second);
            await secondCtx.SaveChangesAsync();
            secondAnalysisId = second.Id;

            var repo = new AnalysisRepository(secondCtx);
            await using var guard = await guardProvider.AcquireGuardAsync(secondAnalysisId, secondToken);
            Assert.True(await repo.FailAsync(secondAnalysisId, secondToken, "Second run failed", guard!));
        }

        await using (var finalCtx = CreateContext())
        {
            var notifications = await finalCtx.BotNotifications
                .AsNoTracking()
                .Where(n => n.UserId == seeded.User.Id)
                .OrderBy(n => n.Id)
                .ToListAsync();
            Assert.Equal(2, notifications.Count);
            Assert.Equal(BotNotificationType.AnalysisCompleted, notifications[0].NotificationType);
            Assert.Equal(BotNotificationType.AnalysisFailed, notifications[1].NotificationType);
        }
    }

    [Fact]
    public async Task TransactionAtomicity_OutboxInsertFailureOrCancellation_RollsBackTerminalAnalysisStatusAndResults()
    {
        var outboxFailureCase = await SeedAnalysisAsync(AnalysisStatus.Running, Guid.NewGuid(), DateTime.UtcNow.AddMinutes(5), createBotAccount: true, notificationsEnabled: true);
        var canceledCase = await SeedAnalysisAsync(AnalysisStatus.Running, Guid.NewGuid(), DateTime.UtcNow.AddMinutes(5), createBotAccount: true, notificationsEnabled: true);
        var invalidResultCase = await SeedAnalysisAsync(AnalysisStatus.Running, Guid.NewGuid(), DateTime.UtcNow.AddMinutes(5), createBotAccount: true, notificationsEnabled: true);

        var guardProvider = new PostgreSqlAnalysisLeaseGuardProvider(_fixture.ConnectionString, _fileLockProvider);

        // 1. Ошибка при сохранении Outbox-события откатывает статус Completed и AnalysisResults
        await using (var context = CreateContext())
        {
            var repo = new AnalysisRepository(context)
            {
                SyncPointBeforeBotNotificationInsertAsync = _ => throw new InvalidOperationException("Simulated Outbox failure")
            };

            await using var guard = await guardProvider.AcquireGuardAsync(outboxFailureCase.Analysis.Id, outboxFailureCase.Analysis.ExecutionToken!.Value);
            var validResults = new List<AnalysisResult>
            {
                new()
                {
                    RuleId = 1,
                    FilePath = "Test.cs",
                    LineNumber = 1,
                    Rule = "CSHARP001",
                    Message = "Msg",
                    Severity = Severity.Warning
                }
            };

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repo.CompleteAsync(outboxFailureCase.Analysis.Id, outboxFailureCase.Analysis.ExecutionToken!.Value, validResults, guard!));
        }

        // 2. Отмена CancellationToken перед вставкой Outbox откатывает статус Failed
        await using (var context = CreateContext())
        {
            using var cts = new CancellationTokenSource();
            var repo = new AnalysisRepository(context)
            {
                SyncPointBeforeBotNotificationInsertAsync = _ =>
                {
                    cts.Cancel();
                    return Task.CompletedTask;
                }
            };

            await using var guard = await guardProvider.AcquireGuardAsync(canceledCase.Analysis.Id, canceledCase.Analysis.ExecutionToken!.Value);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                repo.FailAsync(canceledCase.Analysis.Id, canceledCase.Analysis.ExecutionToken!.Value, "Canceled test", guard!, cts.Token));
        }

        // 3. Ошибка сохранения AnalysisResults (FK violation) откатывает транзакцию и не оставляет Outbox-записи
        await using (var context = CreateContext())
        {
            var repo = new AnalysisRepository(context);
            await using var guard = await guardProvider.AcquireGuardAsync(invalidResultCase.Analysis.Id, invalidResultCase.Analysis.ExecutionToken!.Value);
            var invalidResults = new List<AnalysisResult>
            {
                new()
                {
                    RuleId = 999999,
                    FilePath = "Broken.cs",
                    LineNumber = 1,
                    Rule = "MISSING_RULE",
                    Message = "Msg",
                    Severity = Severity.Error
                }
            };

            await Assert.ThrowsAsync<DbUpdateException>(() =>
                repo.CompleteAsync(invalidResultCase.Analysis.Id, invalidResultCase.Analysis.ExecutionToken!.Value, invalidResults, guard!));
        }

        await using var verifyContext = CreateContext();
        foreach (var testCase in new[] { outboxFailureCase, canceledCase, invalidResultCase })
        {
            var analysis = await verifyContext.Analyses.AsNoTracking().SingleAsync(a => a.Id == testCase.Analysis.Id);
            Assert.Equal(AnalysisStatus.Running, analysis.Status);
            Assert.Null(analysis.CompletedAt);
            Assert.Empty(await verifyContext.AnalysisResults.AsNoTracking().Where(r => r.AnalysisId == testCase.Analysis.Id).ToListAsync());
            Assert.Empty(await verifyContext.BotNotifications.AsNoTracking().Where(n => n.UserId == testCase.User.Id).ToListAsync());
        }
    }

    [Fact]
    public async Task Concurrency_CompleteAsyncAndUnlinkAsync_NeverFailForeignKeyAndLeaveConsistentState()
    {
        var seeded = await SeedAnalysisAsync(AnalysisStatus.Running, Guid.NewGuid(), DateTime.UtcNow.AddMinutes(5), createBotAccount: true, notificationsEnabled: true);
        var guardProvider = new PostgreSqlAnalysisLeaseGuardProvider(_fixture.ConnectionString, _fileLockProvider);

        var completeTask = Task.Run(async () =>
        {
            await using var ctx = CreateContext();
            var repo = new AnalysisRepository(ctx);
            await using var guard = await guardProvider.AcquireGuardAsync(seeded.Analysis.Id, seeded.Analysis.ExecutionToken!.Value);
            Assert.NotNull(guard);
            var ok = await repo.CompleteAsync(seeded.Analysis.Id, seeded.Analysis.ExecutionToken!.Value, [], guard);
            Assert.True(ok);
        });

        var unlinkTask = Task.Run(async () =>
        {
            await using var ctx = CreateContext();
            var botService = new BotIntegrationService(
                new UserRepository(ctx),
                new BotAccountRepository(ctx),
                new BotLinkTokenRepository(ctx),
                new BotNotificationRepository(ctx),
                BotOptions.ValidateAndNormalize(5, null));
            await botService.UnlinkAsync(seeded.User.Id);
        });

        await Task.WhenAll(completeTask, unlinkTask);

        await using var verifyCtx = CreateContext();
        var savedAnalysis = await verifyCtx.Analyses.AsNoTracking().SingleAsync(a => a.Id == seeded.Analysis.Id);
        Assert.Equal(AnalysisStatus.Completed, savedAnalysis.Status);
        Assert.Null(await verifyCtx.BotAccounts.AsNoTracking().FirstOrDefaultAsync(b => b.UserId == seeded.User.Id));

        // Ни одно уведомление не должно остаться в состоянии готовности к захвату (ClaimBatchAsync = empty)
        var outboxService = new BotOutboxService(
            new BotNotificationRepository(verifyCtx),
            BotOptions.ValidateAndNormalize(5, null));
        var claimed = await outboxService.ClaimBatchAsync(10);
        Assert.Empty(claimed.Items);
    }

    private AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_fixture.ConnectionString)
            .Options;

        return new AppDbContext(options);
    }

    private sealed record SeededData(User User, Project Project, Commit Commit, Analysis Analysis, BotAccount? BotAccount);

    private async Task<SeededData> SeedAnalysisAsync(
        AnalysisStatus status,
        Guid executionToken,
        DateTime leaseExpiration,
        bool createBotAccount,
        bool notificationsEnabled,
        int attemptCount = 1,
        int maxAttempts = 3)
    {
        await using var context = CreateContext();

        var user = new User
        {
            Username = $"stage6_{Guid.NewGuid():N}"[..18],
            PasswordHash = "hash",
            RoleId = 2
        };
        context.Users.Add(user);
        await context.SaveChangesAsync();

        BotAccount? botAccount = null;
        if (createBotAccount)
        {
            var suffix = Math.Abs(BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0)) % 1_000_000_000L + 100_000L;
            botAccount = new BotAccount
            {
                UserId = user.Id,
                BotUserId = suffix,
                BotChatId = suffix + 1_000_000_000L,
                BotUsername = "stage6_tester",
                IsNotificationsEnabled = notificationsEnabled,
                LinkedAt = DateTime.UtcNow
            };
            context.BotAccounts.Add(botAccount);
            await context.SaveChangesAsync();
        }

        var project = new Project
        {
            Name = $"Proj_{Guid.NewGuid():N}"[..16],
            RepoUrl = "https://github.com/test/stage6",
            OwnerId = user.Id
        };
        context.Projects.Add(project);
        await context.SaveChangesAsync();

        var commit = new Commit
        {
            ProjectId = project.Id,
            CommitHash = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N")[..8],
            GitHubUrl = "https://github.com/test/stage6/commit/abc",
            CommitDate = DateTime.UtcNow
        };
        context.Commits.Add(commit);
        await context.SaveChangesAsync();

        var analysis = new Analysis
        {
            CommitId = commit.Id,
            Status = status,
            CreatedAt = DateTime.UtcNow,
            StartedAt = status == AnalysisStatus.Running ? DateTime.UtcNow : null,
            ExecutionToken = status == AnalysisStatus.Running ? executionToken : null,
            LeaseExpiration = status == AnalysisStatus.Running ? leaseExpiration : null,
            AttemptCount = attemptCount,
            MaxAttempts = maxAttempts
        };
        context.Analyses.Add(analysis);
        await context.SaveChangesAsync();

        return new SeededData(user, project, commit, analysis, botAccount);
    }
}
