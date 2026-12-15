using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using NetScope.Backend.Infrastructure.Repository;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace NetScope.Backend.Tests.Integration;

public sealed class PostgreSqlBotIntegrationTests : IClassFixture<PostgreSqlFixture>
{
    private readonly PostgreSqlFixture _fixture;

    public PostgreSqlBotIntegrationTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task BotAccountRepository_AddAndLookup_PersistsWithDefaultNotificationsEnabled()
    {
        await _fixture.ResetDatabaseAsync();

        await using var context = CreateContext();
        var user = await SeedUserAsync(context, "bot_owner_1");
        var repository = new BotAccountRepository(context);

        var linkedAt = new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);
        var account = new BotAccount
        {
            UserId = user.Id,
            BotUserId = 9001001L,
            BotChatId = 8001001L,
            BotUsername = "netscope_tester",
            LinkedAt = linkedAt
        };

        await repository.AddAsync(account);
        Assert.True(account.Id > 0);

        await using var verifyContext = CreateContext();
        var verifyRepository = new BotAccountRepository(verifyContext);

        var byId = await verifyRepository.GetByIdAsync(account.Id);
        var byUserId = await verifyRepository.GetByUserIdAsync(user.Id);
        var byBotUserId = await verifyRepository.GetByBotUserIdAsync(9001001L);

        Assert.NotNull(byId);
        Assert.NotNull(byUserId);
        Assert.NotNull(byBotUserId);
        Assert.Equal(account.Id, byUserId.Id);
        Assert.Equal(account.Id, byBotUserId.Id);
        Assert.Equal(user.Id, byId.UserId);
        Assert.Equal(9001001L, byId.BotUserId);
        Assert.Equal(8001001L, byId.BotChatId);
        Assert.Equal("netscope_tester", byId.BotUsername);
        Assert.True(byId.IsNotificationsEnabled);
        Assert.Equal(linkedAt, byId.LinkedAt);
        Assert.Null(byId.LastInteractionAt);

        var interactedAt = linkedAt.AddMinutes(10);
        byId.IsNotificationsEnabled = false;
        byId.LastInteractionAt = interactedAt;
        await verifyRepository.UpdateAsync(byId);

        await using var afterUpdateContext = CreateContext();
        var afterUpdateRepo = new BotAccountRepository(afterUpdateContext);
        var updated = await afterUpdateRepo.GetByIdAsync(account.Id);
        Assert.NotNull(updated);
        Assert.False(updated.IsNotificationsEnabled);
        Assert.Equal(interactedAt, updated.LastInteractionAt);
    }

    [Fact]
    public async Task BotAccounts_IsNotificationsEnabled_DefaultsToTrueInDatabase_WhenInsertedWithoutExplicitValue()
    {
        await _fixture.ResetDatabaseAsync();

        await using var context = CreateContext();
        var user = await SeedUserAsync(context, "bot_default_notify");

        await using var connection = new NpgsqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO "BotAccounts" ("UserId", "BotUserId", "BotChatId", "LinkedAt")
            VALUES (@userId, @botUserId, @botChatId, @linkedAt)
            RETURNING "IsNotificationsEnabled";
            """;
        cmd.Parameters.AddWithValue("userId", user.Id);
        cmd.Parameters.AddWithValue("botUserId", 9001002L);
        cmd.Parameters.AddWithValue("botChatId", 8001002L);
        cmd.Parameters.AddWithValue("linkedAt", DateTime.UtcNow);

        var result = await cmd.ExecuteScalarAsync();
        Assert.Equal(true, result);
    }

    [Fact]
    public async Task BotAccounts_DuplicateUserId_ThrowsUniqueViolation()
    {
        await _fixture.ResetDatabaseAsync();

        await using var context = CreateContext();
        var user = await SeedUserAsync(context, "dup_user_bot");
        var repository = new BotAccountRepository(context);

        await repository.AddAsync(new BotAccount
        {
            UserId = user.Id,
            BotUserId = 100001L,
            BotChatId = 200001L,
            LinkedAt = DateTime.UtcNow
        });

        await using var secondContext = CreateContext();
        var secondRepository = new BotAccountRepository(secondContext);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() =>
            secondRepository.AddAsync(new BotAccount
            {
                UserId = user.Id,
                BotUserId = 100002L,
                BotChatId = 200002L,
                LinkedAt = DateTime.UtcNow
            }));

        var pgEx = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, pgEx.SqlState);
        Assert.Equal("IX_BotAccounts_UserId", pgEx.ConstraintName);
    }

    [Fact]
    public async Task BotAccounts_DuplicateBotUserId_ThrowsUniqueViolation()
    {
        await _fixture.ResetDatabaseAsync();

        await using var context = CreateContext();
        var user1 = await SeedUserAsync(context, "dup_botuser_1");
        var user2 = await SeedUserAsync(context, "dup_botuser_2");
        var repository = new BotAccountRepository(context);

        await repository.AddAsync(new BotAccount
        {
            UserId = user1.Id,
            BotUserId = 555666777L,
            BotChatId = 111L,
            LinkedAt = DateTime.UtcNow
        });

        await using var secondContext = CreateContext();
        var secondRepository = new BotAccountRepository(secondContext);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() =>
            secondRepository.AddAsync(new BotAccount
            {
                UserId = user2.Id,
                BotUserId = 555666777L,
                BotChatId = 222L,
                LinkedAt = DateTime.UtcNow
            }));

        var pgEx = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, pgEx.SqlState);
        Assert.Equal("IX_BotAccounts_BotUserId", pgEx.ConstraintName);
    }

    [Fact]
    public async Task BotLinkTokens_DuplicateTokenHash_ThrowsUniqueViolation()
    {
        await _fixture.ResetDatabaseAsync();

        await using var context = CreateContext();
        var user1 = await SeedUserAsync(context, "token_user_1");
        var user2 = await SeedUserAsync(context, "token_user_2");
        var repository = new BotLinkTokenRepository(context);

        var now = DateTime.UtcNow;
        await repository.AddAsync(new BotLinkToken
        {
            UserId = user1.Id,
            TokenHash = "sha256-same-hash-value",
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(5)
        });

        await using var secondContext = CreateContext();
        var secondRepository = new BotLinkTokenRepository(secondContext);

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() =>
            secondRepository.AddAsync(new BotLinkToken
            {
                UserId = user2.Id,
                TokenHash = "sha256-same-hash-value",
                CreatedAt = now,
                ExpiresAt = now.AddMinutes(5)
            }));

        var pgEx = Assert.IsType<PostgresException>(ex.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, pgEx.SqlState);
        Assert.Equal("IX_BotLinkTokens_TokenHash", pgEx.ConstraintName);
    }

    [Fact]
    public async Task BotLinkTokenRepository_GetByHashAndGetActive_FiltersConsumedRevokedAndExpiredTokens()
    {
        await _fixture.ResetDatabaseAsync();

        await using var context = CreateContext();
        var user = await SeedUserAsync(context, "token_filter_user");
        var repository = new BotLinkTokenRepository(context);

        var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

        var activeToken = new BotLinkToken
        {
            UserId = user.Id,
            TokenHash = "hash-active",
            CreatedAt = now.AddMinutes(-1),
            ExpiresAt = now.AddMinutes(4)
        };
        var expiredToken = new BotLinkToken
        {
            UserId = user.Id,
            TokenHash = "hash-expired",
            CreatedAt = now.AddMinutes(-10),
            ExpiresAt = now.AddMinutes(-1)
        };
        var consumedToken = new BotLinkToken
        {
            UserId = user.Id,
            TokenHash = "hash-consumed",
            CreatedAt = now.AddMinutes(-2),
            ExpiresAt = now.AddMinutes(3),
            ConsumedAt = now.AddMinutes(-1)
        };
        var revokedToken = new BotLinkToken
        {
            UserId = user.Id,
            TokenHash = "hash-revoked",
            CreatedAt = now.AddMinutes(-2),
            ExpiresAt = now.AddMinutes(3),
            RevokedAt = now.AddMinutes(-1)
        };

        await repository.AddAsync(activeToken);
        await repository.AddAsync(expiredToken);
        await repository.AddAsync(consumedToken);
        await repository.AddAsync(revokedToken);

        var byHash = await repository.GetByTokenHashAsync("hash-active");
        Assert.NotNull(byHash);
        Assert.Equal(activeToken.Id, byHash.Id);

        var activeTokens = await repository.GetActiveByUserIdAsync(user.Id, now);
        var single = Assert.Single(activeTokens);
        Assert.Equal(activeToken.Id, single.Id);

        single.RevokedAt = now;
        await repository.UpdateAsync(single);

        var activeAfterRevoke = await repository.GetActiveByUserIdAsync(user.Id, now);
        Assert.Empty(activeAfterRevoke);
    }

    [Fact]
    public async Task BotNotificationRepository_JsonbPayloadAndMethods_PersistAndQueryCorrectly()
    {
        await _fixture.ResetDatabaseAsync();

        await using var context = CreateContext();
        var user = await SeedUserAsync(context, "outbox_user");
        var accountRepo = new BotAccountRepository(context);
        var notificationRepo = new BotNotificationRepository(context);

        var account = new BotAccount
        {
            UserId = user.Id,
            BotUserId = 777001L,
            BotChatId = 777002L,
            LinkedAt = DateTime.UtcNow
        };
        await accountRepo.AddAsync(account);

        var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
        var payloadJson = "{\"analysisId\":42,\"projectId\":7,\"projectName\":\"NetScope\",\"status\":\"Completed\"}";
        var claimToken = Guid.NewGuid();

        var dueNotification = new BotNotification
        {
            UserId = user.Id,
            BotAccountId = account.Id,
            NotificationType = BotNotificationType.AnalysisCompleted,
            Payload = payloadJson,
            Status = BotNotificationStatus.Pending,
            Attempts = 0,
            CreatedAt = now.AddMinutes(-2),
            NextAttemptAt = now.AddMinutes(-1)
        };

        var futureNotification = new BotNotification
        {
            UserId = user.Id,
            BotAccountId = account.Id,
            NotificationType = BotNotificationType.AnalysisFailed,
            Payload = "{\"analysisId\":43,\"status\":\"Failed\"}",
            Status = BotNotificationStatus.Pending,
            Attempts = 1,
            CreatedAt = now.AddMinutes(-1),
            NextAttemptAt = now.AddMinutes(5),
            LastError = "Temporary timeout"
        };

        var processingNotification = new BotNotification
        {
            UserId = user.Id,
            BotAccountId = account.Id,
            NotificationType = BotNotificationType.AnalysisCompleted,
            Payload = "{\"analysisId\":44,\"status\":\"Completed\"}",
            Status = BotNotificationStatus.Processing,
            Attempts = 0,
            CreatedAt = now,
            NextAttemptAt = now,
            LockedUntil = now.AddMinutes(1),
            ClaimToken = claimToken
        };

        await notificationRepo.AddAsync(dueNotification);
        await notificationRepo.AddAsync(futureNotification);
        await notificationRepo.AddAsync(processingNotification);

        await using var verifyContext = CreateContext();
        var verifyRepo = new BotNotificationRepository(verifyContext);

        var loaded = await verifyRepo.GetByIdAsync(processingNotification.Id);
        Assert.NotNull(loaded);
        Assert.Equal(BotNotificationType.AnalysisCompleted, loaded.NotificationType);
        Assert.Equal(BotNotificationStatus.Processing, loaded.Status);
        Assert.Equal(claimToken, loaded.ClaimToken);
        Assert.Equal(account.Id, loaded.BotAccountId);

        var byUser = await verifyRepo.GetByUserIdAsync(user.Id);
        Assert.Equal(3, byUser.Count);

        var pending = await verifyRepo.GetPendingAsync(now, maxCount: 10);
        var due = Assert.Single(pending);
        Assert.Equal(dueNotification.Id, due.Id);
        Assert.Contains("\"analysisId\": 42", due.Payload, StringComparison.Ordinal);

        loaded.Status = BotNotificationStatus.Sent;
        loaded.SentAt = now.AddSeconds(5);
        loaded.ClaimToken = null;
        await verifyRepo.UpdateAsync(loaded);

        await using var afterUpdateCtx = CreateContext();
        var afterUpdateNotification = await new BotNotificationRepository(afterUpdateCtx).GetByIdAsync(processingNotification.Id);
        Assert.NotNull(afterUpdateNotification);
        Assert.Equal(BotNotificationStatus.Sent, afterUpdateNotification.Status);
        Assert.Equal(now.AddSeconds(5), afterUpdateNotification.SentAt);
        Assert.Null(afterUpdateNotification.ClaimToken);

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        await using var colTypeCmd = conn.CreateCommand();
        colTypeCmd.CommandText = """
            SELECT data_type
            FROM information_schema.columns
            WHERE table_schema = 'public'
              AND table_name = 'BotNotificationOutbox'
              AND column_name = 'Payload';
            """;
        var columnType = await colTypeCmd.ExecuteScalarAsync();
        Assert.Equal("jsonb", columnType);

        var invalidJsonEx = await Assert.ThrowsAsync<DbUpdateException>(async () =>
        {
            await using var invalidCtx = CreateContext();
            var invalidRepo = new BotNotificationRepository(invalidCtx);
            await invalidRepo.AddAsync(new BotNotification
            {
                UserId = user.Id,
                NotificationType = BotNotificationType.AnalysisFailed,
                Payload = "{invalid-json",
                Status = BotNotificationStatus.Pending,
                CreatedAt = now,
                NextAttemptAt = now
            });
        });

        var pgEx = Assert.IsType<PostgresException>(invalidJsonEx.InnerException);
        Assert.Equal(PostgresErrorCodes.InvalidTextRepresentation, pgEx.SqlState);
    }

    [Fact]
    public async Task ForeignKeys_EnforceUserExistence_CascadeOnUserDelete_AndSetNullOnBotAccountDelete()
    {
        await _fixture.ResetDatabaseAsync();

        await using (var invalidCtx = CreateContext())
        {
            var repo = new BotAccountRepository(invalidCtx);
            var fkEx = await Assert.ThrowsAsync<DbUpdateException>(() =>
                repo.AddAsync(new BotAccount
                {
                    UserId = 999999,
                    BotUserId = 12345L,
                    BotChatId = 12345L,
                    LinkedAt = DateTime.UtcNow
                }));

            var pgEx = Assert.IsType<PostgresException>(fkEx.InnerException);
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, pgEx.SqlState);
        }

        await using var context = CreateContext();
        var user = await SeedUserAsync(context, "fk_cascade_user");
        var accountRepo = new BotAccountRepository(context);
        var tokenRepo = new BotLinkTokenRepository(context);
        var notificationRepo = new BotNotificationRepository(context);

        var account = new BotAccount
        {
            UserId = user.Id,
            BotUserId = 888001L,
            BotChatId = 888002L,
            LinkedAt = DateTime.UtcNow
        };
        await accountRepo.AddAsync(account);

        var token = new BotLinkToken
        {
            UserId = user.Id,
            TokenHash = "fk-cascade-token-hash",
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddMinutes(5)
        };
        await tokenRepo.AddAsync(token);

        var notification = new BotNotification
        {
            UserId = user.Id,
            BotAccountId = account.Id,
            NotificationType = BotNotificationType.AnalysisCompleted,
            Payload = "{\"analysisId\":100}",
            Status = BotNotificationStatus.Pending,
            CreatedAt = DateTime.UtcNow,
            NextAttemptAt = DateTime.UtcNow
        };
        await notificationRepo.AddAsync(notification);

        // Deleting BotAccount sets BotNotificationOutbox.BotAccountId to NULL
        await accountRepo.DeleteAsync(account);

        await using (var checkAfterUnlink = CreateContext())
        {
            var remainingNotification = await checkAfterUnlink.BotNotifications.AsNoTracking().FirstOrDefaultAsync(n => n.Id == notification.Id);
            Assert.NotNull(remainingNotification);
            Assert.Null(remainingNotification.BotAccountId);
        }

        // Deleting User cascades to BotLinkTokens and BotNotificationOutbox
        await using (var deleteCtx = CreateContext())
        {
            var trackedUser = await deleteCtx.Users.FirstAsync(u => u.Id == user.Id);
            deleteCtx.Users.Remove(trackedUser);
            await deleteCtx.SaveChangesAsync();
        }

        await using (var verifyCtx = CreateContext())
        {
            Assert.False(await verifyCtx.BotAccounts.AnyAsync(a => a.UserId == user.Id));
            Assert.False(await verifyCtx.BotLinkTokens.AnyAsync(t => t.UserId == user.Id));
            Assert.False(await verifyCtx.BotNotifications.AnyAsync(n => n.UserId == user.Id));
        }
    }

    [Fact]
    public async Task AddBotIntegration_Migration_UpAndDown_Succeeds()
    {
        await using var isolatedContainer = new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("courseproject_bot_migration_test")
            .WithUsername("test_user")
            .WithPassword("test_password")
            .Build();

        await isolatedContainer.StartAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(isolatedContainer.GetConnectionString())
            .Options;

        await using (var context = new AppDbContext(options))
        {
            await context.Database.MigrateAsync();
        }

        await using (var conn = new NpgsqlConnection(isolatedContainer.GetConnectionString()))
        {
            await conn.OpenAsync();
            Assert.True(await TableExistsAsync(conn, "BotAccounts"));
            Assert.True(await TableExistsAsync(conn, "BotLinkTokens"));
            Assert.True(await TableExistsAsync(conn, "BotNotificationOutbox"));
        }

        await using (var context = new AppDbContext(options))
        {
            await context.Database.MigrateAsync("20261203081602_AddDomainLookupsRulesAndCommitMetadata");
        }

        await using (var conn = new NpgsqlConnection(isolatedContainer.GetConnectionString()))
        {
            await conn.OpenAsync();
            Assert.False(await TableExistsAsync(conn, "BotAccounts"));
            Assert.False(await TableExistsAsync(conn, "BotLinkTokens"));
            Assert.False(await TableExistsAsync(conn, "BotNotificationOutbox"));
        }

        await using (var context = new AppDbContext(options))
        {
            await context.Database.MigrateAsync();
            var pending = await context.Database.GetPendingMigrationsAsync();
            Assert.Empty(pending);
        }
    }

    [Fact]
    public void ApiDiContainer_ResolvesBotRepositories()
    {
        using var factory = new ApiWebApplicationFactory(_fixture);
        using var scope = factory.Services.CreateScope();

        Assert.IsType<BotAccountRepository>(scope.ServiceProvider.GetRequiredService<IBotAccountRepository>());
        Assert.IsType<BotLinkTokenRepository>(scope.ServiceProvider.GetRequiredService<IBotLinkTokenRepository>());
        Assert.IsType<BotNotificationRepository>(scope.ServiceProvider.GetRequiredService<IBotNotificationRepository>());
    }

    private AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_fixture.ConnectionString)
            .Options;

        return new AppDbContext(options);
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

    private static async Task<bool> TableExistsAsync(NpgsqlConnection connection, string tableName)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT EXISTS (
                SELECT 1
                FROM information_schema.tables
                WHERE table_schema = 'public'
                  AND table_name = @tableName
            );
            """;
        cmd.Parameters.AddWithValue("tableName", tableName);

        var result = await cmd.ExecuteScalarAsync();
        return result is true;
    }
}
