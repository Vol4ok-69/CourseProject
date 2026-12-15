using System.Data;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace NetScope.Backend.Infrastructure.Repository;

public class BotAccountRepository(AppDbContext context) : IBotAccountRepository
{
    private static readonly SemaphoreSlim _syncLock = new(1, 1);
    public async Task<BotAccount?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return await context.BotAccounts
            .FirstOrDefaultAsync(account => account.Id == id, cancellationToken);
    }

    public async Task<BotAccount?> GetByUserIdAsync(int userId, CancellationToken cancellationToken = default)
    {
        return await context.BotAccounts
            .FirstOrDefaultAsync(account => account.UserId == userId, cancellationToken);
    }

    public async Task<BotAccount?> GetByBotUserIdAsync(long botUserId, CancellationToken cancellationToken = default)
    {
        return await context.BotAccounts
            .FirstOrDefaultAsync(account => account.BotUserId == botUserId, cancellationToken);
    }

    public async Task AddAsync(BotAccount botAccount, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(botAccount);

        await context.BotAccounts.AddAsync(botAccount, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(BotAccount botAccount, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(botAccount);

        context.BotAccounts.Update(botAccount);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(BotAccount botAccount, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(botAccount);

        context.BotAccounts.Remove(botAccount);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IBotIntegrationTransaction> BeginUserSyncTransactionAsync(
        int userId,
        CancellationToken cancellationToken = default)
    {
        if (context.Database.IsNpgsql())
        {
            var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

            await context.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock(hashtext('bot_user_sync'), {0});",
                [userId],
                cancellationToken);

            return new NpgsqlBotIntegrationTransaction(transaction, context);
        }

        return await BeginNonNpgsqlTransactionAsync(cancellationToken);
    }

    public async Task<IBotIntegrationTransaction> BeginLinkRedemptionTransactionAsync(
        int userId,
        long botUserId,
        CancellationToken cancellationToken = default)
    {
        if (context.Database.IsNpgsql())
        {
            var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

            // Строгий порядок блокировок (сначала userId, затем botUserId) предотвращает взаимоблокировки.
            await context.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock(hashtext('bot_user_sync'), {0});",
                [userId],
                cancellationToken);

            await context.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock({0});",
                [botUserId],
                cancellationToken);

            return new NpgsqlBotIntegrationTransaction(transaction, context);
        }

        return await BeginNonNpgsqlTransactionAsync(cancellationToken);
    }

    private async Task<IBotIntegrationTransaction> BeginNonNpgsqlTransactionAsync(CancellationToken cancellationToken)
    {
        await _syncLock.WaitAsync(cancellationToken);

        IDbContextTransaction? transaction = null;
        try
        {
            if (context.Database.CurrentTransaction == null && context.Database.IsRelational())
            {
                transaction = await context.Database.BeginTransactionAsync(cancellationToken);
            }
        }
        catch
        {
            // Поставщики без поддержки реляционных транзакций (InMemory)
        }

        return new InMemoryBotIntegrationTransaction(_syncLock, transaction, context);
    }

    private sealed class NpgsqlBotIntegrationTransaction(
        IDbContextTransaction transaction,
        AppDbContext context) : IBotIntegrationTransaction
    {
        private bool _completed;

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            await transaction.CommitAsync(cancellationToken);
            _completed = true;
        }

        public async Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            await transaction.RollbackAsync(cancellationToken);
            context.ChangeTracker.Clear();
            _completed = true;
        }

        public async ValueTask DisposeAsync()
        {
            if (!_completed)
            {
                try
                {
                    await transaction.RollbackAsync();
                    context.ChangeTracker.Clear();
                }
                catch
                {
                }
            }

            await transaction.DisposeAsync();
        }
    }

    private sealed class InMemoryBotIntegrationTransaction(
        SemaphoreSlim semaphore,
        IDbContextTransaction? transaction,
        AppDbContext context) : IBotIntegrationTransaction
    {
        private bool _completed;
        private int _disposed;

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            if (transaction != null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            _completed = true;
        }

        public async Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            if (transaction != null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            context.ChangeTracker.Clear();
            _completed = true;
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                if (!_completed)
                {
                    if (transaction != null)
                    {
                        try
                        {
                            await transaction.RollbackAsync();
                        }
                        catch
                        {
                        }
                    }

                    context.ChangeTracker.Clear();
                }

                if (transaction != null)
                {
                    await transaction.DisposeAsync();
                }

                semaphore.Release();
            }
        }
    }
}
