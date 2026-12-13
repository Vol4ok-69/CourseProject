using Application.Interfaces.Repositories;
using Domain.Entities;
using Domain.Enums;
using Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Repository;

public class BotNotificationRepository(AppDbContext context) : IBotNotificationRepository
{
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
}
