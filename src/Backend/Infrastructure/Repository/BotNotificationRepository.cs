using System.Data;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace NetScope.Backend.Infrastructure.Repository;

public class BotNotificationRepository(AppDbContext context) : IBotNotificationRepository
{
    private static readonly SemaphoreSlim _syncLock = new(1, 1);

    private sealed class ClaimCandidateRow
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public int BotAccountId { get; set; }
        public long BotUserId { get; set; }
        public long BotChatId { get; set; }
        public string NotificationType { get; set; } = null!;
        public string Payload { get; set; } = null!;
        public int Attempts { get; set; }
        public DateTime CreatedAt { get; set; }
    }
    public async Task<BotNotification?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return await context.BotNotifications
            .FirstOrDefaultAsync(notification => notification.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<BotNotification>> GetByUserIdAsync(int userId, CancellationToken cancellationToken = default)
    {
        return await context.BotNotifications
            .AsNoTracking()
            .Where(notification => notification.UserId == userId)
            .OrderByDescending(notification => notification.CreatedAt)
            .ThenByDescending(notification => notification.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BotNotification>> GetPendingAsync(
        DateTime utcNow,
        int maxCount,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxCount, 1);

        return await context.BotNotifications
            .AsNoTracking()
            .Where(notification =>
                notification.Status == BotNotificationStatus.Pending &&
                notification.NextAttemptAt <= utcNow)
            .OrderBy(notification => notification.NextAttemptAt)
            .ThenBy(notification => notification.Id)
            .Take(maxCount)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(BotNotification notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        await context.BotNotifications.AddAsync(notification, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(BotNotification notification, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notification);

        context.BotNotifications.Update(notification);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> CancelPendingAndProcessingByUserIdAsync(
        int userId,
        int? botAccountId,
        CancellationToken cancellationToken = default)
    {
        if (context.Database.IsRelational())
        {
            var affected = await context.BotNotifications
                .Where(notification =>
                    notification.UserId == userId &&
                    (botAccountId == null || notification.BotAccountId == botAccountId || notification.BotAccountId == null) &&
                    (notification.Status == BotNotificationStatus.Pending || notification.Status == BotNotificationStatus.Processing))
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(notification => notification.Status, BotNotificationStatus.Cancelled)
                        .SetProperty(notification => notification.ClaimToken, (Guid?)null)
                        .SetProperty(notification => notification.LockedUntil, (DateTime?)null),
                    cancellationToken);

            foreach (var entry in context.ChangeTracker.Entries<BotNotification>())
            {
                if (entry.State != EntityState.Detached &&
                    entry.Entity.UserId == userId &&
                    (botAccountId == null || entry.Entity.BotAccountId == botAccountId || entry.Entity.BotAccountId == null) &&
                    entry.Entity.Status is BotNotificationStatus.Pending or BotNotificationStatus.Processing)
                {
                    entry.Entity.Status = BotNotificationStatus.Cancelled;
                    entry.Entity.ClaimToken = null;
                    entry.Entity.LockedUntil = null;
                    entry.Property(n => n.Status).IsModified = false;
                    entry.Property(n => n.ClaimToken).IsModified = false;
                    entry.Property(n => n.LockedUntil).IsModified = false;
                }
            }

            return affected;
        }

        var notifications = await context.BotNotifications
            .Where(notification =>
                notification.UserId == userId &&
                (botAccountId == null || notification.BotAccountId == botAccountId || notification.BotAccountId == null) &&
                (notification.Status == BotNotificationStatus.Pending || notification.Status == BotNotificationStatus.Processing))
            .ToListAsync(cancellationToken);

        foreach (var notification in notifications)
        {
            notification.Status = BotNotificationStatus.Cancelled;
            notification.ClaimToken = null;
            notification.LockedUntil = null;
        }

        if (notifications.Count > 0)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return notifications.Count;
    }

    public async Task<IReadOnlyList<ClaimedBotNotificationRecord>> ClaimBatchAsync(
        int batchSize,
        int maxAttempts,
        TimeSpan leaseDuration,
        DateTime utcNow,
        Func<Guid> claimTokenFactory,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(leaseDuration, TimeSpan.Zero);
        ArgumentNullException.ThrowIfNull(claimTokenFactory);

        var utcNowUtc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var leaseUntilUtc = DateTime.SpecifyKind(utcNowUtc.Add(leaseDuration), DateTimeKind.Utc);

        if (context.Database.IsNpgsql())
        {
            await using var transaction = await context.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

            var pBatchSize = new NpgsqlParameter("batchSize", NpgsqlDbType.Integer) { Value = batchSize };
            var pMaxAttempts = new NpgsqlParameter("maxAttempts", NpgsqlDbType.Integer) { Value = maxAttempts };
            var pUtcNow = new NpgsqlParameter("utcNow", NpgsqlDbType.TimestampTz) { Value = utcNowUtc };

            const string selectSql = """
                SELECT
                    n."Id" AS "Id",
                    n."UserId" AS "UserId",
                    n."BotAccountId" AS "BotAccountId",
                    a."BotUserId" AS "BotUserId",
                    a."BotChatId" AS "BotChatId",
                    n."NotificationType" AS "NotificationType",
                    n."Payload"::text AS "Payload",
                    n."Attempts" AS "Attempts",
                    n."CreatedAt" AS "CreatedAt"
                FROM "BotNotificationOutbox" AS n
                INNER JOIN "BotAccounts" AS a
                    ON a."Id" = n."BotAccountId"
                   AND a."UserId" = n."UserId"
                WHERE a."IsNotificationsEnabled" = TRUE
                  AND n."Attempts" < @maxAttempts
                  AND (
                      (n."Status" = 'Pending' AND n."NextAttemptAt" <= @utcNow)
                      OR
                      (n."Status" = 'Processing' AND (n."LockedUntil" IS NULL OR n."LockedUntil" <= @utcNow))
                  )
                ORDER BY n."NextAttemptAt" ASC, n."Id" ASC
                LIMIT @batchSize
                FOR UPDATE OF n SKIP LOCKED
                FOR SHARE OF a SKIP LOCKED
                """;

            var candidates = await context.Database
                .SqlQueryRaw<ClaimCandidateRow>(selectSql, pBatchSize, pMaxAttempts, pUtcNow)
                .ToListAsync(cancellationToken);

            if (candidates.Count == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return [];
            }

            var claimTokens = new Guid[candidates.Count];
            var candidateIds = new int[candidates.Count];

            for (var i = 0; i < candidates.Count; i++)
            {
                candidateIds[i] = candidates[i].Id;
                claimTokens[i] = claimTokenFactory();
            }

            var pIds = new NpgsqlParameter("ids", NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = candidateIds };
            var pTokens = new NpgsqlParameter("tokens", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = claimTokens };
            var pLeaseUntil = new NpgsqlParameter("leaseUntil", NpgsqlDbType.TimestampTz) { Value = leaseUntilUtc };

            const string updateSql = """
                UPDATE "BotNotificationOutbox" AS n
                SET "Status" = 'Processing',
                    "LockedUntil" = @leaseUntil,
                    "ClaimToken" = batch."ClaimToken"
                FROM unnest(@ids, @tokens) AS batch("Id", "ClaimToken")
                WHERE n."Id" = batch."Id"
                """;

            await context.Database.ExecuteSqlRawAsync(updateSql, [pIds, pTokens, pLeaseUntil], cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var tokenMap = new Dictionary<int, Guid>(candidates.Count);
            var result = new List<ClaimedBotNotificationRecord>(candidates.Count);

            for (var i = 0; i < candidates.Count; i++)
            {
                var candidate = candidates[i];
                var claimToken = claimTokens[i];
                tokenMap[candidate.Id] = claimToken;

                result.Add(new ClaimedBotNotificationRecord(
                    candidate.Id,
                    candidate.UserId,
                    candidate.BotAccountId,
                    candidate.BotUserId,
                    candidate.BotChatId,
                    Enum.Parse<BotNotificationType>(candidate.NotificationType),
                    candidate.Payload,
                    claimToken,
                    candidate.Attempts,
                    DateTime.SpecifyKind(candidate.CreatedAt, DateTimeKind.Utc),
                    leaseUntilUtc));
            }

            foreach (var entry in context.ChangeTracker.Entries<BotNotification>())
            {
                if (entry.State != EntityState.Detached && tokenMap.TryGetValue(entry.Entity.Id, out var claimToken))
                {
                    entry.Entity.Status = BotNotificationStatus.Processing;
                    entry.Entity.LockedUntil = leaseUntilUtc;
                    entry.Entity.ClaimToken = claimToken;
                    entry.Property(n => n.Status).IsModified = false;
                    entry.Property(n => n.LockedUntil).IsModified = false;
                    entry.Property(n => n.ClaimToken).IsModified = false;
                }
            }

            return result;
        }

        await _syncLock.WaitAsync(cancellationToken);
        try
        {
            var candidates = await context.BotNotifications
                .Join(
                    context.BotAccounts,
                    notification => new { Id = notification.BotAccountId, notification.UserId },
                    account => new { Id = (int?)account.Id, account.UserId },
                    (notification, account) => new { Notification = notification, Account = account })
                .Where(pair =>
                    pair.Account.IsNotificationsEnabled &&
                    pair.Notification.Attempts < maxAttempts &&
                    ((pair.Notification.Status == BotNotificationStatus.Pending && pair.Notification.NextAttemptAt <= utcNowUtc) ||
                     (pair.Notification.Status == BotNotificationStatus.Processing && (pair.Notification.LockedUntil == null || pair.Notification.LockedUntil <= utcNowUtc))))
                .OrderBy(pair => pair.Notification.NextAttemptAt)
                .ThenBy(pair => pair.Notification.Id)
                .Take(batchSize)
                .ToListAsync(cancellationToken);

            if (candidates.Count == 0)
            {
                return [];
            }

            var claimed = new List<ClaimedBotNotificationRecord>(candidates.Count);
            foreach (var pair in candidates)
            {
                var claimToken = claimTokenFactory();
                pair.Notification.Status = BotNotificationStatus.Processing;
                pair.Notification.LockedUntil = leaseUntilUtc;
                pair.Notification.ClaimToken = claimToken;

                claimed.Add(new ClaimedBotNotificationRecord(
                    pair.Notification.Id,
                    pair.Notification.UserId,
                    pair.Account.Id,
                    pair.Account.BotUserId,
                    pair.Account.BotChatId,
                    pair.Notification.NotificationType,
                    pair.Notification.Payload,
                    claimToken,
                    pair.Notification.Attempts,
                    pair.Notification.CreatedAt,
                    leaseUntilUtc));
            }

            await context.SaveChangesAsync(cancellationToken);
            return claimed;
        }
        finally
        {
            _syncLock.Release();
        }
    }

    public async Task<BotNotificationUpdateResult> AcknowledgeAsync(
        int notificationId,
        Guid claimToken,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(notificationId);
        if (claimToken == Guid.Empty)
        {
            throw new ArgumentException("ClaimToken не может быть пустым.", nameof(claimToken));
        }

        var utcNowUtc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);

        if (context.Database.IsNpgsql())
        {
            var pId = new NpgsqlParameter("id", NpgsqlDbType.Integer) { Value = notificationId };
            var pClaimToken = new NpgsqlParameter("claimToken", NpgsqlDbType.Uuid) { Value = claimToken };
            var pUtcNow = new NpgsqlParameter("utcNow", NpgsqlDbType.TimestampTz) { Value = utcNowUtc };

            const string sql = """
                UPDATE "BotNotificationOutbox"
                SET "Status" = 'Sent',
                    "SentAt" = @utcNow,
                    "ClaimToken" = NULL,
                    "LockedUntil" = NULL
                WHERE "Id" = @id
                  AND "Status" = 'Processing'
                  AND "ClaimToken" = @claimToken
                """;

            var affected = await context.Database.ExecuteSqlRawAsync(sql, [pId, pClaimToken, pUtcNow], cancellationToken);
            if (affected > 0)
            {
                foreach (var entry in context.ChangeTracker.Entries<BotNotification>())
                {
                    if (entry.State != EntityState.Detached && entry.Entity.Id == notificationId)
                    {
                        entry.Entity.Status = BotNotificationStatus.Sent;
                        entry.Entity.SentAt = utcNowUtc;
                        entry.Entity.ClaimToken = null;
                        entry.Entity.LockedUntil = null;
                        entry.Property(n => n.Status).IsModified = false;
                        entry.Property(n => n.SentAt).IsModified = false;
                        entry.Property(n => n.ClaimToken).IsModified = false;
                        entry.Property(n => n.LockedUntil).IsModified = false;
                    }
                }

                return BotNotificationUpdateResult.Updated;
            }

            var exists = await context.BotNotifications
                .AsNoTracking()
                .AnyAsync(n => n.Id == notificationId, cancellationToken);

            return exists ? BotNotificationUpdateResult.Conflict : BotNotificationUpdateResult.NotFound;
        }

        await _syncLock.WaitAsync(cancellationToken);
        try
        {
            var notification = await context.BotNotifications
                .FirstOrDefaultAsync(n => n.Id == notificationId, cancellationToken);

            if (notification is null)
            {
                return BotNotificationUpdateResult.NotFound;
            }

            if (notification.Status != BotNotificationStatus.Processing || notification.ClaimToken != claimToken)
            {
                return BotNotificationUpdateResult.Conflict;
            }

            notification.Status = BotNotificationStatus.Sent;
            notification.SentAt = utcNowUtc;
            notification.ClaimToken = null;
            notification.LockedUntil = null;
            await context.SaveChangesAsync(cancellationToken);

            return BotNotificationUpdateResult.Updated;
        }
        finally
        {
            _syncLock.Release();
        }
    }

    public async Task<BotNotificationRetryResult> RetryAsync(
        int notificationId,
        Guid claimToken,
        int maxAttempts,
        Func<int, DateTime> nextAttemptAtFactory,
        string? lastError,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(notificationId);
        if (claimToken == Guid.Empty)
        {
            throw new ArgumentException("ClaimToken не может быть пустым.", nameof(claimToken));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);
        ArgumentNullException.ThrowIfNull(nextAttemptAtFactory);

        if (context.Database.IsNpgsql())
        {
            await using var transaction = await context.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken);

            foreach (var entry in context.ChangeTracker.Entries<BotNotification>())
            {
                if (entry.Entity.Id == notificationId)
                {
                    entry.State = EntityState.Detached;
                }
            }

            var pId = new NpgsqlParameter("id", NpgsqlDbType.Integer) { Value = notificationId };
            var notification = await context.BotNotifications
                .FromSqlRaw("SELECT * FROM \"BotNotificationOutbox\" WHERE \"Id\" = @id FOR UPDATE", pId)
                .FirstOrDefaultAsync(cancellationToken);

            if (notification is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BotNotificationRetryResult(BotNotificationUpdateResult.NotFound, null, 0, null);
            }

            if (notification.Status != BotNotificationStatus.Processing || notification.ClaimToken != claimToken)
            {
                await transaction.RollbackAsync(cancellationToken);
                return new BotNotificationRetryResult(
                    BotNotificationUpdateResult.Conflict,
                    notification.Status,
                    notification.Attempts,
                    null,
                    notification.UserId);
            }

            var retryResult = ApplyRetryTransition(notification, maxAttempts, nextAttemptAtFactory, lastError);

            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return retryResult;
        }

        await _syncLock.WaitAsync(cancellationToken);
        try
        {
            var notification = await context.BotNotifications
                .FirstOrDefaultAsync(n => n.Id == notificationId, cancellationToken);

            if (notification is null)
            {
                return new BotNotificationRetryResult(BotNotificationUpdateResult.NotFound, null, 0, null);
            }

            if (notification.Status != BotNotificationStatus.Processing || notification.ClaimToken != claimToken)
            {
                return new BotNotificationRetryResult(
                    BotNotificationUpdateResult.Conflict,
                    notification.Status,
                    notification.Attempts,
                    null,
                    notification.UserId);
            }

            var retryResult = ApplyRetryTransition(notification, maxAttempts, nextAttemptAtFactory, lastError);
            await context.SaveChangesAsync(cancellationToken);

            return retryResult;
        }
        finally
        {
            _syncLock.Release();
        }
    }

    private static BotNotificationRetryResult ApplyRetryTransition(
        BotNotification notification,
        int maxAttempts,
        Func<int, DateTime> nextAttemptAtFactory,
        string? lastError)
    {
        var newAttempts = notification.Attempts + 1;
        DateTime? nextAttemptAt = null;

        if (newAttempts >= maxAttempts)
        {
            notification.Status = BotNotificationStatus.Failed;
        }
        else
        {
            nextAttemptAt = DateTime.SpecifyKind(nextAttemptAtFactory(newAttempts), DateTimeKind.Utc);
            notification.Status = BotNotificationStatus.Pending;
            notification.NextAttemptAt = nextAttemptAt.Value;
        }

        notification.Attempts = newAttempts;
        notification.ClaimToken = null;
        notification.LockedUntil = null;
        notification.LastError = lastError;

        return new BotNotificationRetryResult(
            BotNotificationUpdateResult.Updated,
            notification.Status,
            newAttempts,
            nextAttemptAt,
            notification.UserId);
    }
}
