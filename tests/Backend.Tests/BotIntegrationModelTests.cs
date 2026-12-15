using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace NetScope.Backend.Tests;

public sealed class BotIntegrationModelTests
{
    [Fact]
    public void AppDbContext_Model_ContainsBotAccountsConfiguration()
    {
        using var context = CreateInMemoryContext();
        var entity = context.Model.FindEntityType(typeof(BotAccount));

        Assert.NotNull(entity);
        Assert.Equal("BotAccounts", entity.GetTableName());

        var userIdProp = entity.FindProperty(nameof(BotAccount.UserId));
        var botUserIdProp = entity.FindProperty(nameof(BotAccount.BotUserId));
        var botChatIdProp = entity.FindProperty(nameof(BotAccount.BotChatId));
        var botUsernameProp = entity.FindProperty(nameof(BotAccount.BotUsername));
        var isNotificationsEnabledProp = entity.FindProperty(nameof(BotAccount.IsNotificationsEnabled));
        var linkedAtProp = entity.FindProperty(nameof(BotAccount.LinkedAt));
        var lastInteractionAtProp = entity.FindProperty(nameof(BotAccount.LastInteractionAt));

        Assert.NotNull(userIdProp);
        Assert.False(userIdProp.IsNullable);
        Assert.NotNull(botUserIdProp);
        Assert.False(botUserIdProp.IsNullable);
        Assert.NotNull(botChatIdProp);
        Assert.False(botChatIdProp.IsNullable);
        Assert.NotNull(botUsernameProp);
        Assert.True(botUsernameProp.IsNullable);
        Assert.Equal(255, botUsernameProp.GetMaxLength());
        Assert.NotNull(isNotificationsEnabledProp);
        Assert.False(isNotificationsEnabledProp.IsNullable);
        Assert.Equal(true, isNotificationsEnabledProp.GetDefaultValue());
        Assert.NotNull(linkedAtProp);
        Assert.False(linkedAtProp.IsNullable);
        Assert.NotNull(lastInteractionAtProp);
        Assert.True(lastInteractionAtProp.IsNullable);

        var indexes = entity.GetIndexes().ToList();
        var userIdIndex = indexes.SingleOrDefault(i => i.Properties.Select(p => p.Name).SequenceEqual([nameof(BotAccount.UserId)]));
        var botUserIdIndex = indexes.SingleOrDefault(i => i.Properties.Select(p => p.Name).SequenceEqual([nameof(BotAccount.BotUserId)]));
        var botChatIdIndex = indexes.SingleOrDefault(i => i.Properties.Select(p => p.Name).SequenceEqual([nameof(BotAccount.BotChatId)]));

        Assert.NotNull(userIdIndex);
        Assert.True(userIdIndex.IsUnique);
        Assert.Equal("IX_BotAccounts_UserId", userIdIndex.GetDatabaseName());

        Assert.NotNull(botUserIdIndex);
        Assert.True(botUserIdIndex.IsUnique);
        Assert.Equal("IX_BotAccounts_BotUserId", botUserIdIndex.GetDatabaseName());

        Assert.NotNull(botChatIdIndex);
        Assert.False(botChatIdIndex.IsUnique);
        Assert.Equal("IX_BotAccounts_BotChatId", botChatIdIndex.GetDatabaseName());

        var userFk = entity.GetForeignKeys().Single();
        Assert.Equal(typeof(User), userFk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Cascade, userFk.DeleteBehavior);
    }

    [Fact]
    public void AppDbContext_Model_ContainsBotLinkTokensConfiguration()
    {
        using var context = CreateInMemoryContext();
        var entity = context.Model.FindEntityType(typeof(BotLinkToken));

        Assert.NotNull(entity);
        Assert.Equal("BotLinkTokens", entity.GetTableName());

        var userIdProp = entity.FindProperty(nameof(BotLinkToken.UserId));
        var tokenHashProp = entity.FindProperty(nameof(BotLinkToken.TokenHash));
        var createdAtProp = entity.FindProperty(nameof(BotLinkToken.CreatedAt));
        var expiresAtProp = entity.FindProperty(nameof(BotLinkToken.ExpiresAt));
        var consumedAtProp = entity.FindProperty(nameof(BotLinkToken.ConsumedAt));
        var revokedAtProp = entity.FindProperty(nameof(BotLinkToken.RevokedAt));

        Assert.NotNull(userIdProp);
        Assert.False(userIdProp.IsNullable);
        Assert.NotNull(tokenHashProp);
        Assert.False(tokenHashProp.IsNullable);
        Assert.Equal(128, tokenHashProp.GetMaxLength());
        Assert.NotNull(createdAtProp);
        Assert.False(createdAtProp.IsNullable);
        Assert.NotNull(expiresAtProp);
        Assert.False(expiresAtProp.IsNullable);
        Assert.NotNull(consumedAtProp);
        Assert.True(consumedAtProp.IsNullable);
        Assert.NotNull(revokedAtProp);
        Assert.True(revokedAtProp.IsNullable);

        var indexes = entity.GetIndexes().ToList();
        var tokenHashIndex = indexes.SingleOrDefault(i => i.Properties.Select(p => p.Name).SequenceEqual([nameof(BotLinkToken.TokenHash)]));
        var userExpiresIndex = indexes.SingleOrDefault(i => i.Properties.Select(p => p.Name).SequenceEqual([nameof(BotLinkToken.UserId), nameof(BotLinkToken.ExpiresAt)]));

        Assert.NotNull(tokenHashIndex);
        Assert.True(tokenHashIndex.IsUnique);
        Assert.Equal("IX_BotLinkTokens_TokenHash", tokenHashIndex.GetDatabaseName());

        Assert.NotNull(userExpiresIndex);
        Assert.False(userExpiresIndex.IsUnique);
        Assert.Equal("IX_BotLinkTokens_UserId_ExpiresAt", userExpiresIndex.GetDatabaseName());

        var userFk = entity.GetForeignKeys().Single();
        Assert.Equal(typeof(User), userFk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Cascade, userFk.DeleteBehavior);
    }

    [Fact]
    public void AppDbContext_Model_ContainsBotNotificationOutboxConfiguration()
    {
        using var context = CreateInMemoryContext();
        var entity = context.Model.FindEntityType(typeof(BotNotification));

        Assert.NotNull(entity);
        Assert.Equal("BotNotificationOutbox", entity.GetTableName());

        var userIdProp = entity.FindProperty(nameof(BotNotification.UserId));
        var botAccountIdProp = entity.FindProperty(nameof(BotNotification.BotAccountId));
        var typeProp = entity.FindProperty(nameof(BotNotification.NotificationType));
        var payloadProp = entity.FindProperty(nameof(BotNotification.Payload));
        var statusProp = entity.FindProperty(nameof(BotNotification.Status));
        var attemptsProp = entity.FindProperty(nameof(BotNotification.Attempts));
        var createdAtProp = entity.FindProperty(nameof(BotNotification.CreatedAt));
        var nextAttemptAtProp = entity.FindProperty(nameof(BotNotification.NextAttemptAt));
        var lockedUntilProp = entity.FindProperty(nameof(BotNotification.LockedUntil));
        var claimTokenProp = entity.FindProperty(nameof(BotNotification.ClaimToken));
        var sentAtProp = entity.FindProperty(nameof(BotNotification.SentAt));
        var lastErrorProp = entity.FindProperty(nameof(BotNotification.LastError));

        Assert.NotNull(userIdProp);
        Assert.False(userIdProp.IsNullable);
        Assert.NotNull(botAccountIdProp);
        Assert.True(botAccountIdProp.IsNullable);
        Assert.NotNull(typeProp);
        Assert.False(typeProp.IsNullable);
        Assert.Equal(50, typeProp.GetMaxLength());
        Assert.Equal(typeof(BotNotificationType), typeProp.ClrType);
        Assert.NotNull(payloadProp);
        Assert.False(payloadProp.IsNullable);
        Assert.Equal("jsonb", payloadProp.GetColumnType());
        Assert.NotNull(statusProp);
        Assert.False(statusProp.IsNullable);
        Assert.Equal(20, statusProp.GetMaxLength());
        Assert.Equal(typeof(BotNotificationStatus), statusProp.ClrType);
        Assert.NotNull(attemptsProp);
        Assert.False(attemptsProp.IsNullable);
        Assert.Equal(0, attemptsProp.GetDefaultValue());
        Assert.NotNull(createdAtProp);
        Assert.False(createdAtProp.IsNullable);
        Assert.NotNull(nextAttemptAtProp);
        Assert.False(nextAttemptAtProp.IsNullable);
        Assert.NotNull(lockedUntilProp);
        Assert.True(lockedUntilProp.IsNullable);
        Assert.NotNull(claimTokenProp);
        Assert.True(claimTokenProp.IsNullable);
        Assert.NotNull(sentAtProp);
        Assert.True(sentAtProp.IsNullable);
        Assert.NotNull(lastErrorProp);
        Assert.True(lastErrorProp.IsNullable);

        var indexes = entity.GetIndexes().ToList();
        var statusNextAttemptIndex = indexes.SingleOrDefault(i => i.Properties.Select(p => p.Name).SequenceEqual([nameof(BotNotification.Status), nameof(BotNotification.NextAttemptAt)]));
        var userIdIndex = indexes.SingleOrDefault(i => i.Properties.Select(p => p.Name).SequenceEqual([nameof(BotNotification.UserId)]));
        var botAccountIdIndex = indexes.SingleOrDefault(i => i.Properties.Select(p => p.Name).SequenceEqual([nameof(BotNotification.BotAccountId)]));

        Assert.NotNull(statusNextAttemptIndex);
        Assert.False(statusNextAttemptIndex.IsUnique);
        Assert.Equal("IX_BotNotificationOutbox_Status_NextAttemptAt", statusNextAttemptIndex.GetDatabaseName());

        Assert.NotNull(userIdIndex);
        Assert.False(userIdIndex.IsUnique);
        Assert.Equal("IX_BotNotificationOutbox_UserId", userIdIndex.GetDatabaseName());

        Assert.NotNull(botAccountIdIndex);
        Assert.False(botAccountIdIndex.IsUnique);
        Assert.Equal("IX_BotNotificationOutbox_BotAccountId", botAccountIdIndex.GetDatabaseName());

        var foreignKeys = entity.GetForeignKeys().ToList();
        var userFk = foreignKeys.Single(fk => fk.PrincipalEntityType.ClrType == typeof(User));
        var botAccountFk = foreignKeys.Single(fk => fk.PrincipalEntityType.ClrType == typeof(BotAccount));

        Assert.Equal(DeleteBehavior.Cascade, userFk.DeleteBehavior);
        Assert.Equal(DeleteBehavior.SetNull, botAccountFk.DeleteBehavior);
    }

    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=model_test;Username=test;Password=test")
            .Options;

        return new AppDbContext(options);
    }
}
