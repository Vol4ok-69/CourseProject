using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace NetScope.Backend.Infrastructure.Repository;

public class BotLinkTokenRepository(AppDbContext context) : IBotLinkTokenRepository
{
    public async Task<BotLinkToken?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return await context.BotLinkTokens
            .FirstOrDefaultAsync(token => token.Id == id, cancellationToken);
    }

    public async Task<BotLinkToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        return await context.BotLinkTokens
            .FirstOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);
    }

    public async Task<BotLinkToken?> GetByTokenHashForUpdateAsync(string tokenHash, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        if (context.Database.IsNpgsql())
        {
            // При повторном чтении под FOR UPDATE отсоединяем ранее загруженный снимок строки,
            // чтобы гарантированно получить актуальное зафиксированное состояние после снятия блокировки.
            foreach (var entry in context.ChangeTracker.Entries<BotLinkToken>())
            {
                if (entry.Entity.TokenHash == tokenHash)
                {
                    entry.State = EntityState.Detached;
                }
            }

            return await context.BotLinkTokens
                .FromSqlRaw("SELECT * FROM \"BotLinkTokens\" WHERE \"TokenHash\" = {0} FOR UPDATE", tokenHash)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return await context.BotLinkTokens
            .FirstOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);
    }

    public async Task<IReadOnlyList<BotLinkToken>> GetActiveByUserIdAsync(
        int userId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        return await context.BotLinkTokens
            .Where(token =>
                token.UserId == userId &&
                token.ConsumedAt == null &&
                token.RevokedAt == null &&
                token.ExpiresAt > utcNow)
            .OrderByDescending(token => token.CreatedAt)
            .ThenByDescending(token => token.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(BotLinkToken token, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(token);

        await context.BotLinkTokens.AddAsync(token, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(BotLinkToken token, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(token);

        context.BotLinkTokens.Update(token);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> RevokeActiveByUserIdAsync(
        int userId,
        DateTime revokedAt,
        CancellationToken cancellationToken = default)
    {
        if (context.Database.IsRelational())
        {
            var affected = await context.BotLinkTokens
                .Where(token =>
                    token.UserId == userId &&
                    token.ConsumedAt == null &&
                    token.RevokedAt == null)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(token => token.RevokedAt, revokedAt),
                    cancellationToken);

            foreach (var entry in context.ChangeTracker.Entries<BotLinkToken>())
            {
                if (entry.State != EntityState.Detached &&
                    entry.Entity.UserId == userId &&
                    entry.Entity.ConsumedAt is null &&
                    entry.Entity.RevokedAt is null)
                {
                    entry.Entity.RevokedAt = revokedAt;
                    entry.Property(t => t.RevokedAt).IsModified = false;
                }
            }

            return affected;
        }

        var activeTokens = await context.BotLinkTokens
            .Where(token =>
                token.UserId == userId &&
                token.ConsumedAt == null &&
                token.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.RevokedAt = revokedAt;
        }

        if (activeTokens.Count > 0)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return activeTokens.Count;
    }
}
