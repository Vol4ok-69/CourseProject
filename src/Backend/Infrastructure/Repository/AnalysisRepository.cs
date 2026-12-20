using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Interfaces;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using NpgsqlTypes;
using System.Data;

namespace NetScope.Backend.Infrastructure.Repository;

public class AnalysisRepository(AppDbContext context) : IAnalysisRepository
{
    private static readonly SemaphoreSlim _syncLock = new(1, 1);

    public int? GetConnectionProcessId()
    {
        try
        {
            if (context.Database.IsNpgsql() && context.Database.GetDbConnection() is NpgsqlConnection conn)
            {
                if (conn.State == ConnectionState.Closed)
                {
                    conn.Open();
                    var pid = conn.ProcessID;
                    conn.Close();
                    return pid > 0 ? pid : null;
                }
                return conn.ProcessID > 0 ? conn.ProcessID : null;
            }
        }
        catch
        {
        }
        return null;
    }

    public async Task<(Analysis? Analysis, int? ProcessId)> GetAnalysisWithProcessIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (context.Database.IsNpgsql())
        {
            var conn = context.Database.GetDbConnection();
            var wasClosed = conn.State == ConnectionState.Closed;
            if (wasClosed)
            {
                await conn.OpenAsync(cancellationToken);
            }
            try
            {
                var pid = (conn as NpgsqlConnection)?.ProcessID;
                var analysis = await context.Analyses
                    .AsNoTracking()
                    .AsSplitQuery()
                    .Include(a => a.Results)
                        .ThenInclude(r => r.AnalysisRule)
                    .Include(a => a.Commit)
                        .ThenInclude(c => c.Project)
                    .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
                return (analysis, pid > 0 ? pid : null);
            }
            finally
            {
                if (wasClosed && conn.State == ConnectionState.Open)
                {
                    await conn.CloseAsync();
                }
            }
        }

        var fallback = await GetByIdAsync(id, cancellationToken);
        return (fallback, null);
    }

    public async Task<Analysis?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        return await context.Analyses
            .AsNoTracking()
            .AsSplitQuery()
            .Include(analysis => analysis.Results)
                .ThenInclude(r => r.AnalysisRule)
            .Include(analysis => analysis.Commit)
                .ThenInclude(commit => commit.Project)
            .FirstOrDefaultAsync(analysis => analysis.Id == id, cancellationToken);
    }

    public async Task<(IReadOnlyList<Analysis> Items, int TotalCount)> GetByCommitIdAsync(
        int commitId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var query = context.Analyses
            .AsNoTracking()
            .Where(analysis => analysis.CommitId == commitId);

        var totalCount = await query.CountAsync(cancellationToken);

        var offset = ((long)page - 1) * pageSize;
        if (offset >= totalCount || offset > int.MaxValue)
        {
            return ([], totalCount);
        }

        var items = await query
            .AsSplitQuery()
            .Include(analysis => analysis.Results)
                .ThenInclude(r => r.AnalysisRule)
            .OrderByDescending(analysis => analysis.CreatedAt)
            .ThenByDescending(analysis => analysis.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<(IReadOnlyList<Analysis> Items, int TotalCount)> GetByProjectIdAsync(
        int projectId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var query = context.Analyses
            .AsNoTracking()
            .Where(analysis => analysis.Commit.ProjectId == projectId);

        var totalCount = await query.CountAsync(cancellationToken);

        var offset = ((long)page - 1) * pageSize;
        if (offset >= totalCount || offset > int.MaxValue)
        {
            return ([], totalCount);
        }

        var items = await query
            .Include(analysis => analysis.Commit)
            .OrderByDescending(analysis => analysis.CreatedAt)
            .ThenByDescending(analysis => analysis.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<(IReadOnlyList<GlobalAnalysisListItemDto> Items, int TotalCount)> GetGlobalPagedAsync(
        int? ownerId,
        int? projectId,
        AnalysisStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);

        var query = context.Analyses.AsNoTracking();

        if (ownerId.HasValue)
        {
            query = query.Where(a => a.Commit.Project.OwnerId == ownerId.Value);
        }

        if (projectId.HasValue)
        {
            query = query.Where(a => a.Commit.ProjectId == projectId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(a => a.Status == status.Value);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var offset = ((long)page - 1) * pageSize;
        if (offset >= totalCount || offset > int.MaxValue)
        {
            return ([], totalCount);
        }

        var items = await query
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(a => new GlobalAnalysisListItemDto
            {
                Id = a.Id,
                ProjectId = a.Commit.ProjectId,
                ProjectName = a.Commit.Project.Name,
                CommitId = a.CommitId,
                CommitHash = a.Commit.CommitHash,
                CommitMessage = a.Commit.Message,
                CommitDate = a.Commit.CommitDate,
                Status = a.Status,
                CreatedAt = a.CreatedAt,
                StartedAt = a.StartedAt,
                CompletedAt = a.CompletedAt,
                ErrorMessage = a.ErrorMessage
            })
            .ToListAsync(cancellationToken);

        if (items.Count > 0)
        {
            var analysisIds = items.Select(i => i.Id).ToList();
            var severityCounts = await context.AnalysisResults
                .AsNoTracking()
                .Where(r => analysisIds.Contains(r.AnalysisId))
                .GroupBy(r => new { r.AnalysisId, r.Severity })
                .Select(g => new
                {
                    g.Key.AnalysisId,
                    g.Key.Severity,
                    Count = g.Count()
                })
                .ToListAsync(cancellationToken);

            var countsByAnalysis = severityCounts
                .GroupBy(x => x.AnalysisId)
                .ToDictionary(g => g.Key, g => g.ToList());

            foreach (var item in items)
            {
                if (!countsByAnalysis.TryGetValue(item.Id, out var counts))
                {
                    continue;
                }

                foreach (var entry in counts)
                {
                    item.FindingsCount += entry.Count;
                    switch (entry.Severity)
                    {
                        case Severity.Critical:
                            item.CriticalCount += entry.Count;
                            break;
                        case Severity.Error:
                            item.ErrorCount += entry.Count;
                            break;
                        case Severity.Warning:
                            item.WarningCount += entry.Count;
                            break;
                        case Severity.Info:
                            item.InfoCount += entry.Count;
                            break;
                    }
                }
            }
        }

        return (items, totalCount);
    }

    public async Task<Analysis?> GetLatestByProjectIdAsync(int projectId, CancellationToken cancellationToken = default)
    {
        return await context.Analyses
            .AsNoTracking()
            .AsSplitQuery()
            .Where(analysis => analysis.Commit.ProjectId == projectId)
            .Include(analysis => analysis.Results)
                .ThenInclude(r => r.AnalysisRule)
            .Include(analysis => analysis.Commit)
                .ThenInclude(commit => commit.Project)
            .OrderByDescending(analysis => analysis.CreatedAt)
            .ThenByDescending(analysis => analysis.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Analysis?> GetByIdForProjectAsync(int analysisId, int projectId, CancellationToken cancellationToken = default)
    {
        return await context.Analyses
            .AsNoTracking()
            .AsSplitQuery()
            .Where(analysis => analysis.Id == analysisId && analysis.Commit.ProjectId == projectId)
            .Include(analysis => analysis.Results)
                .ThenInclude(r => r.AnalysisRule)
            .Include(analysis => analysis.Commit)
                .ThenInclude(commit => commit.Project)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Analysis?> GetPreviousCompletedForProjectAsync(
        int projectId,
        DateTime beforeCreatedAt,
        int beforeId,
        CancellationToken cancellationToken = default)
    {
        return await context.Analyses
            .AsNoTracking()
            .AsSplitQuery()
            .Where(analysis =>
                analysis.Commit.ProjectId == projectId &&
                analysis.Status == AnalysisStatus.Completed &&
                (analysis.CreatedAt < beforeCreatedAt ||
                 (analysis.CreatedAt == beforeCreatedAt && analysis.Id < beforeId)))
            .Include(analysis => analysis.Results)
                .ThenInclude(r => r.AnalysisRule)
            .Include(analysis => analysis.Commit)
                .ThenInclude(commit => commit.Project)
            .OrderByDescending(analysis => analysis.CreatedAt)
            .ThenByDescending(analysis => analysis.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Analysis?> GetLatestCompletedByCommitIdAsync(
        int commitId,
        CancellationToken cancellationToken = default)
    {
        return await context.Analyses
            .AsNoTracking()
            .AsSplitQuery()
            .Where(analysis =>
                analysis.CommitId == commitId &&
                analysis.Status == AnalysisStatus.Completed)
            .Include(analysis => analysis.Results)
                .ThenInclude(r => r.AnalysisRule)
            .Include(analysis => analysis.Commit)
                .ThenInclude(commit => commit.Project)
            .OrderByDescending(analysis => analysis.CreatedAt)
            .ThenByDescending(analysis => analysis.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<AnalysisResult?> GetResultByIdAsync(int resultId, CancellationToken cancellationToken = default)
    {
        return await context.AnalysisResults
            .AsNoTracking()
            .Include(r => r.AnalysisRule)
            .Include(r => r.Analysis)
                .ThenInclude(a => a.Commit)
                    .ThenInclude(c => c.Project)
            .FirstOrDefaultAsync(r => r.Id == resultId, cancellationToken);
    }

    public async Task<int?> GetProjectIdByAnalysisIdAsync(int analysisId, CancellationToken cancellationToken = default)
    {
        return await context.Analyses
            .AsNoTracking()
            .Where(a => a.Id == analysisId)
            .Select(a => (int?)a.Commit.ProjectId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<(IReadOnlyList<AnalysisResult> Items, int TotalCount)> QueryResultsAsync(
        int analysisId,
        IReadOnlyCollection<Severity>? severities,
        string sortBy,
        bool sortDescending,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = context.AnalysisResults
            .AsNoTracking()
            .Include(r => r.AnalysisRule)
            .Where(r => r.AnalysisId == analysisId);

        if (severities is { Count: > 0 })
        {
            query = query.Where(r => severities.Contains(r.Severity));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var orderedQuery = sortBy.ToLowerInvariant() switch
        {
            "linenumber" => sortDescending
                ? query.OrderByDescending(r => r.LineNumber).ThenByDescending(r => r.Id)
                : query.OrderBy(r => r.LineNumber).ThenBy(r => r.Id),
            "filepath" => sortDescending
                ? query.OrderByDescending(r => r.FilePath).ThenByDescending(r => r.Id)
                : query.OrderBy(r => r.FilePath).ThenBy(r => r.Id),
            "id" => sortDescending
                ? query.OrderByDescending(r => r.Id)
                : query.OrderBy(r => r.Id),
            _ => sortDescending
                ? query.OrderByDescending(r => r.Severity).ThenByDescending(r => r.Id)
                : query.OrderBy(r => r.Severity).ThenBy(r => r.Id)
        };

        var skip = (page - 1) * pageSize;
        var items = await orderedQuery
            .Skip(skip)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task AddAsync(Analysis analysis, CancellationToken cancellationToken = default)
    {
        await context.Analyses.AddAsync(analysis, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(Analysis analysis, CancellationToken cancellationToken = default)
    {
        context.Analyses.Update(analysis);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> HasActiveAnalysisAsync(int commitId, CancellationToken cancellationToken = default)
    {
        return await context.Analyses
            .AsNoTracking()
            .AnyAsync(a => a.CommitId == commitId &&
                           (a.Status == AnalysisStatus.Pending || a.Status == AnalysisStatus.Running),
                      cancellationToken);
    }

    public async Task<IAnalysisRepositoryTransaction> BeginEnqueueTransactionAsync(int commitId, CancellationToken cancellationToken = default)
    {
        if (context.Database.IsNpgsql())
        {
            var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

            await context.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock(hashtext('analysis_enqueue_' || {0}::text));",
                [commitId],
                cancellationToken);

            return new NpgsqlAnalysisRepositoryTransaction(transaction, context);
        }
        else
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
            }

            return new InMemoryAnalysisRepositoryTransaction(_syncLock, transaction, context);
        }
    }

    private sealed class AnalysisCandidateRow
    {
        public int Id { get; set; }
        public int Status { get; set; }
        public int AttemptCount { get; set; }
        public int MaxAttempts { get; set; }
        public DateTime? LeaseExpiration { get; set; }
    }

    public async Task<Analysis?> TryAcquireNextPendingOrStaleAsync(
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var executionToken = Guid.NewGuid();

        if (context.Database.IsNpgsql())
        {
            var skippedCandidateIds = new List<int>();
            const int maxCandidateSkips = 50;

            while (skippedCandidateIds.Count < maxCandidateSkips)
            {
                await using var transaction = await context.Database.BeginTransactionAsync(
                    IsolationLevel.ReadCommitted,
                    cancellationToken);

                var skippedParam = new NpgsqlParameter("skippedCandidateIds", NpgsqlDbType.Array | NpgsqlDbType.Integer)
                {
                    Value = skippedCandidateIds.ToArray()
                };
                var skippedCountParam = new NpgsqlParameter("skippedCount", NpgsqlDbType.Integer)
                {
                    Value = skippedCandidateIds.Count
                };

                var candidates = await context.Database
                    .SqlQueryRaw<AnalysisCandidateRow>(
                        """
                        SELECT "Id", "AnalysisStatusId" AS "Status", "AttemptCount", "MaxAttempts", "LeaseExpiration"
                        FROM "Analyses"
                        WHERE ("AnalysisStatusId" = 0
                           OR ("AnalysisStatusId" = 1 AND ("LeaseExpiration" IS NULL OR "LeaseExpiration" < clock_timestamp())))
                          AND ("NextAttemptAt" IS NULL OR "NextAttemptAt" <= clock_timestamp())
                          AND (@skippedCount = 0 OR "Id" != ALL(@skippedCandidateIds))
                          AND NOT EXISTS (
                              SELECT 1 FROM pg_locks
                              WHERE locktype = 'advisory'
                                AND classid = hashtext('netscope_analysis_workspace')
                                AND objid = "Analyses"."Id"
                                AND objsubid = 2
                                AND granted = true
                          )
                        ORDER BY "CreatedAt" ASC
                        LIMIT 1
                        FOR UPDATE SKIP LOCKED
                        """,
                        skippedCountParam,
                        skippedParam)
                    .ToListAsync(cancellationToken);

                if (candidates.Count == 0)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return null;
                }

                var candidate = candidates[0];

                // Poison Pill: если задача Running, срок аренды истёк, и исчерпан лимит попыток
                if (candidate.Status == (int)AnalysisStatus.Running &&
                    candidate.LeaseExpiration.HasValue &&
                    candidate.AttemptCount >= candidate.MaxAttempts)
                {
                    var pFailId = new NpgsqlParameter("id", NpgsqlDbType.Integer) { Value = candidate.Id };
                    var failedAffected = await context.Database.ExecuteSqlRawAsync(
                        """
                        UPDATE "Analyses"
                        SET "AnalysisStatusId" = 3,
                            "CompletedAt" = clock_timestamp(),
                            "LeaseExpiration" = NULL,
                            "ErrorMessage" = 'Превышен лимит попыток выполнения анализа (' || "AttemptCount"::text || '/' || "MaxAttempts"::text || '). Задача переведена в статус сбоя (Poison Pill).'
                        WHERE "Id" = @id
                          AND "AnalysisStatusId" = 1
                          AND "LeaseExpiration" < clock_timestamp()
                          AND "AttemptCount" >= "MaxAttempts"
                        """,
                        [pFailId],
                        cancellationToken);

                    if (failedAffected > 0)
                    {
                        await EnqueueTerminalNotificationAsync(
                            context,
                            candidate.Id,
                            AnalysisStatus.Failed,
                            [],
                            cancellationToken);
                    }

                    try
                    {
                        await transaction.CommitAsync(cancellationToken);
                    }
                    catch
                    {
                        context.ChangeTracker.Clear();
                        throw;
                    }
                    skippedCandidateIds.Add(candidate.Id);
                    continue;
                }

                // Атомарно захватываем transaction-level advisory lock в едином пространстве ключей netscope_analysis_workspace.
                var pLockId = new NpgsqlParameter("id", NpgsqlDbType.Integer) { Value = candidate.Id };
                var isLockAcquired = await context.Database
                    .SqlQueryRaw<bool>(
                        """
                        SELECT pg_try_advisory_xact_lock(hashtext('netscope_analysis_workspace'), @id) AS "Value"
                        """,
                        pLockId)
                    .SingleAsync(cancellationToken);

                if (!isLockAcquired)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    skippedCandidateIds.Add(candidate.Id);
                    continue;
                }

                var pAcquireId = new NpgsqlParameter("id", NpgsqlDbType.Integer) { Value = candidate.Id };
                var pLeaseSec = new NpgsqlParameter("leaseSeconds", NpgsqlDbType.Double) { Value = leaseDuration.TotalSeconds };
                var pToken = new NpgsqlParameter("token", NpgsqlDbType.Uuid) { Value = executionToken };

                var updated = await context.Database.ExecuteSqlRawAsync(
                    """
                    UPDATE "Analyses"
                    SET "AnalysisStatusId" = 1,
                        "StartedAt" = COALESCE("StartedAt", clock_timestamp()),
                        "LeaseExpiration" = clock_timestamp() + make_interval(secs => @leaseSeconds),
                        "ExecutionToken" = @token,
                        "AttemptCount" = "AttemptCount" + 1,
                        "NextAttemptAt" = NULL
                    WHERE "Id" = @id
                    """,
                    [pAcquireId, pLeaseSec, pToken],
                    cancellationToken);

                if (updated == 0)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    skippedCandidateIds.Add(candidate.Id);
                    continue;
                }

                var analysis = await context.Analyses
                    .Include(a => a.Commit)
                        .ThenInclude(c => c.Project)
                    .FirstOrDefaultAsync(a => a.Id == candidate.Id, cancellationToken);

                if (analysis == null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return null;
                }

                try
                {
                    await transaction.CommitAsync(cancellationToken);
                }
                catch
                {
                    context.ChangeTracker.Clear();
                    throw;
                }
                return analysis;
            }

            return null;
        }
        else
        {
            // Потокобезопасная синхронизация для тестовых сред (SQLite / InMemory)
            await _syncLock.WaitAsync(cancellationToken);
            try
            {
                var candidate = await context.Analyses
                    .Include(a => a.Commit)
                        .ThenInclude(c => c.Project)
                    .Where(a => (a.Status == AnalysisStatus.Pending ||
                                (a.Status == AnalysisStatus.Running && (a.LeaseExpiration == null || a.LeaseExpiration < now)))
                             && (a.NextAttemptAt == null || a.NextAttemptAt <= now))
                    .OrderBy(a => a.CreatedAt)
                    .FirstOrDefaultAsync(cancellationToken);

                if (candidate == null)
                {
                    return null;
                }

                if (candidate.Status == AnalysisStatus.Running && candidate.AttemptCount >= candidate.MaxAttempts)
                {
                    await using var poisonPillTransaction = context.Database.IsRelational()
                        ? await context.Database.BeginTransactionAsync(cancellationToken)
                        : null;

                    try
                    {
                        candidate.Status = AnalysisStatus.Failed;
                        candidate.CompletedAt = now;
                        candidate.LeaseExpiration = null;
                        candidate.ErrorMessage = $"Превышен лимит попыток выполнения анализа ({candidate.AttemptCount}/{candidate.MaxAttempts}). Задача переведена в статус сбоя (Poison Pill).";
                        await context.SaveChangesAsync(cancellationToken);

                        await EnqueueTerminalNotificationAsync(
                            context,
                            candidate.Id,
                            AnalysisStatus.Failed,
                            [],
                            cancellationToken);

                        if (poisonPillTransaction != null)
                        {
                            await poisonPillTransaction.CommitAsync(cancellationToken);
                        }
                    }
                    catch
                    {
                        if (poisonPillTransaction != null)
                        {
                            await poisonPillTransaction.RollbackAsync(CancellationToken.None);
                        }

                        context.ChangeTracker.Clear();
                        throw;
                    }

                    return null;
                }

                candidate.Status = AnalysisStatus.Running;
                candidate.StartedAt ??= now;
                candidate.LeaseExpiration = now.Add(leaseDuration);
                candidate.ExecutionToken = executionToken;
                candidate.AttemptCount++;
                candidate.NextAttemptAt = null;

                await context.SaveChangesAsync(cancellationToken);
                return candidate;
            }
            finally
            {
                _syncLock.Release();
            }
        }
    }

    public async Task<bool> RenewLeaseAsync(
        int analysisId,
        Guid executionToken,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default)
    {
        if (context.Database.IsNpgsql())
        {
            var pId = new NpgsqlParameter("id", NpgsqlDbType.Integer) { Value = analysisId };
            var pToken = new NpgsqlParameter("token", NpgsqlDbType.Uuid) { Value = executionToken };
            var pLeaseSec = new NpgsqlParameter("leaseSeconds", NpgsqlDbType.Double) { Value = leaseDuration.TotalSeconds };

            var affected = await context.Database.ExecuteSqlRawAsync(
                """
                UPDATE "Analyses"
                SET "LeaseExpiration" = clock_timestamp() + make_interval(secs => @leaseSeconds)
                WHERE "Id" = @id
                  AND "ExecutionToken" = @token
                  AND "AnalysisStatusId" = 1
                  AND "LeaseExpiration" >= clock_timestamp()
                """,
                [pId, pToken, pLeaseSec],
                cancellationToken);

            return affected > 0;
        }
        else
        {
            var now = DateTime.UtcNow;
            var newExpiration = now.Add(leaseDuration);

            var affected = await context.Analyses
                .Where(a => a.Id == analysisId &&
                            a.ExecutionToken == executionToken &&
                            a.Status == AnalysisStatus.Running &&
                            a.LeaseExpiration != null && a.LeaseExpiration >= now)
                .ExecuteUpdateAsync(setter => setter
                    .SetProperty(a => a.LeaseExpiration, newExpiration),
                    cancellationToken);

            if (affected == 0)
            {
                return false;
            }

            var local = context.Analyses.Local.FirstOrDefault(a => a.Id == analysisId);
            local?.LeaseExpiration = newExpiration;

            return true;
        }
    }

    private AppDbContext CreateGuardDbContext(NpgsqlConnection guardConnection)
    {
        var builder = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(guardConnection);

        try
        {
            var coreExtension = context.GetService<IDbContextOptions>()?
                .FindExtension<CoreOptionsExtension>();

            if (coreExtension?.Interceptors != null)
            {
                builder.AddInterceptors(coreExtension.Interceptors);
            }
        }
        catch
        {
        }

        return new AppDbContext(builder.Options);
    }

    public async Task<bool> CompleteAsync(
        int analysisId,
        Guid executionToken,
        IReadOnlyList<AnalysisResult> results,
        IAnalysisLeaseGuard guard,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(guard);

        if (!guard.IsAcquired)
        {
            return false;
        }

        var now = DateTime.UtcNow;

        if (context.Database.IsNpgsql())
        {
            if (guard.Connection is not NpgsqlConnection guardConnection || guardConnection.State != ConnectionState.Open)
            {
                return false;
            }

            await using var guardContext = CreateGuardDbContext(guardConnection);
            await using var transaction = await guardContext.Database.BeginTransactionAsync(cancellationToken);

            var pId = new NpgsqlParameter("id", NpgsqlDbType.Integer) { Value = analysisId };
            var pToken = new NpgsqlParameter("token", NpgsqlDbType.Uuid) { Value = executionToken };

            const string sql = """
                UPDATE "Analyses"
                SET "AnalysisStatusId" = 2,
                    "CompletedAt" = clock_timestamp(),
                    "LeaseExpiration" = NULL,
                    "ErrorMessage" = NULL,
                    "NextAttemptAt" = NULL
                WHERE "Id" = @id
                  AND "ExecutionToken" = @token
                  AND "AnalysisStatusId" = 1
                  AND "LeaseExpiration" >= clock_timestamp()
                  AND EXISTS (
                      SELECT 1 FROM pg_locks
                      WHERE locktype = 'advisory'
                        AND classid = hashtext('netscope_analysis_workspace')
                        AND objid = @id
                        AND objsubid = 2
                        AND pid = pg_backend_pid()
                        AND mode = 'ShareLock'
                        AND granted = true
                  )
                """;

            var affected = await guardContext.Database.ExecuteSqlRawAsync(sql, [pId, pToken], cancellationToken);
            if (affected == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            if (results.Count > 0)
            {
                foreach (var result in results)
                {
                    result.AnalysisId = analysisId;
                    guardContext.AnalysisResults.Add(result);
                }

                await guardContext.SaveChangesAsync(cancellationToken);
            }

            await EnqueueTerminalNotificationAsync(
                guardContext,
                analysisId,
                AnalysisStatus.Completed,
                results,
                cancellationToken);

            try
            {
                await transaction.CommitAsync(cancellationToken);
            }
            catch
            {
                guardContext.ChangeTracker.Clear();
                context.ChangeTracker.Clear();
                throw;
            }

            var local = context.Analyses.Local.FirstOrDefault(a => a.Id == analysisId);
            if (local != null)
            {
                local.Status = AnalysisStatus.Completed;
                local.CompletedAt = now;
                local.LeaseExpiration = null;
            }

            return true;
        }
        else
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            var affected = await context.Analyses
                .Where(a => a.Id == analysisId &&
                            a.ExecutionToken == executionToken &&
                            a.Status == AnalysisStatus.Running &&
                            a.LeaseExpiration != null && a.LeaseExpiration >= now)
                .ExecuteUpdateAsync(setter => setter
                    .SetProperty(a => a.Status, AnalysisStatus.Completed)
                    .SetProperty(a => a.CompletedAt, now)
                    .SetProperty(a => a.LeaseExpiration, (DateTime?)null),
                    cancellationToken);

            if (affected == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            if (results.Count > 0)
            {
                foreach (var result in results)
                {
                    result.AnalysisId = analysisId;
                    context.AnalysisResults.Add(result);
                }

                await context.SaveChangesAsync(cancellationToken);
            }

            await EnqueueTerminalNotificationAsync(
                context,
                analysisId,
                AnalysisStatus.Completed,
                results,
                cancellationToken);

            try
            {
                await transaction.CommitAsync(cancellationToken);
            }
            catch
            {
                context.ChangeTracker.Clear();
                throw;
            }

            var local = context.Analyses.Local.FirstOrDefault(a => a.Id == analysisId);
            if (local != null)
            {
                local.Status = AnalysisStatus.Completed;
                local.CompletedAt = now;
                local.LeaseExpiration = null;
                local.ErrorMessage = null;
                local.NextAttemptAt = null;
            }

            return true;
        }
    }

    public async Task<bool> FailAsync(
        int analysisId,
        Guid executionToken,
        string? errorMessage,
        IAnalysisLeaseGuard guard,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(guard);

        if (!guard.IsAcquired)
        {
            return false;
        }

        var now = DateTime.UtcNow;

        if (context.Database.IsNpgsql())
        {
            if (guard.Connection is not NpgsqlConnection guardConnection || guardConnection.State != ConnectionState.Open)
            {
                return false;
            }

            await using var guardContext = CreateGuardDbContext(guardConnection);
            await using var transaction = await guardContext.Database.BeginTransactionAsync(cancellationToken);

            var pId = new NpgsqlParameter("id", NpgsqlDbType.Integer) { Value = analysisId };
            var pToken = new NpgsqlParameter("token", NpgsqlDbType.Uuid) { Value = executionToken };
            var pError = new NpgsqlParameter("errorMessage", NpgsqlDbType.Text) { Value = (object?)errorMessage ?? DBNull.Value };

            const string sql = """
                UPDATE "Analyses"
                SET "AnalysisStatusId" = 3,
                    "CompletedAt" = clock_timestamp(),
                    "LeaseExpiration" = NULL,
                    "ErrorMessage" = @errorMessage
                WHERE "Id" = @id
                  AND "ExecutionToken" = @token
                  AND "AnalysisStatusId" = 1
                  AND "LeaseExpiration" >= clock_timestamp()
                  AND EXISTS (
                      SELECT 1 FROM pg_locks
                      WHERE locktype = 'advisory'
                        AND classid = hashtext('netscope_analysis_workspace')
                        AND objid = @id
                        AND objsubid = 2
                        AND pid = pg_backend_pid()
                        AND mode = 'ShareLock'
                        AND granted = true
                  )
                """;

            var affected = await guardContext.Database.ExecuteSqlRawAsync(sql, [pId, pToken, pError], cancellationToken);
            if (affected == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            await EnqueueTerminalNotificationAsync(
                guardContext,
                analysisId,
                AnalysisStatus.Failed,
                [],
                cancellationToken);

            try
            {
                await transaction.CommitAsync(cancellationToken);
            }
            catch
            {
                guardContext.ChangeTracker.Clear();
                context.ChangeTracker.Clear();
                throw;
            }

            var local = context.Analyses.Local.FirstOrDefault(a => a.Id == analysisId);
            if (local != null)
            {
                local.Status = AnalysisStatus.Failed;
                local.CompletedAt = now;
                local.LeaseExpiration = null;
                local.ErrorMessage = errorMessage;
            }

            return true;
        }
        else
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            var affected = await context.Analyses
                .Where(a => a.Id == analysisId &&
                            a.ExecutionToken == executionToken &&
                            a.Status == AnalysisStatus.Running &&
                            a.LeaseExpiration != null && a.LeaseExpiration >= now)
                .ExecuteUpdateAsync(setter => setter
                    .SetProperty(a => a.Status, AnalysisStatus.Failed)
                    .SetProperty(a => a.CompletedAt, now)
                    .SetProperty(a => a.LeaseExpiration, (DateTime?)null)
                    .SetProperty(a => a.NextAttemptAt, (DateTime?)null)
                    .SetProperty(a => a.ErrorMessage, errorMessage),
                    cancellationToken);

            if (affected == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            await EnqueueTerminalNotificationAsync(
                context,
                analysisId,
                AnalysisStatus.Failed,
                [],
                cancellationToken);

            try
            {
                await transaction.CommitAsync(cancellationToken);
            }
            catch
            {
                context.ChangeTracker.Clear();
                throw;
            }

            var local = context.Analyses.Local.FirstOrDefault(a => a.Id == analysisId);
            if (local != null)
            {
                local.Status = AnalysisStatus.Failed;
                local.CompletedAt = now;
                local.LeaseExpiration = null;
                local.ErrorMessage = errorMessage;
                local.NextAttemptAt = null;
            }

            return true;
        }
    }

    internal Func<int, Task>? SyncPointAfterStartupRecoveryLockAsync { get; set; }
    internal Func<int, Task>? SyncPointBeforeBotNotificationInsertAsync { get; set; }

    public async Task<bool> TryFailStartupWithoutGuardAsync(
        int analysisId,
        Guid executionToken,
        string errorMessage,
        CancellationToken cancellationToken = default)
    {
        if (executionToken == Guid.Empty)
        {
            return false;
        }

        var now = DateTime.UtcNow;

        if (context.Database.IsNpgsql())
        {
            var connectionString = context.Database.GetConnectionString();
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "Не настроена строка подключения PostgreSQL для синхронизации Startup Recovery.");
            }

            NpgsqlConnection? connection = null;
            var lockAttemptStarted = false;
            var lockAttemptCompleted = false;
            var postgresLockAcquired = false;

            try
            {
                connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync(cancellationToken);

                await using (var lockCommand = connection.CreateCommand())
                {
                    lockCommand.CommandTimeout = 10;
                    lockCommand.CommandText = """
                        SELECT pg_try_advisory_lock(
                            hashtext('netscope_analysis_workspace'),
                            @analysisId);
                        """;
                    lockCommand.Parameters.AddWithValue("analysisId", analysisId);

                    lockAttemptStarted = true;
                    var lockResult = await lockCommand.ExecuteScalarAsync(cancellationToken);
                    lockAttemptCompleted = true;
                    postgresLockAcquired = lockResult is true;
                }

                if (!postgresLockAcquired)
                {
                    return false;
                }

                if (SyncPointAfterStartupRecoveryLockAsync != null)
                {
                    await SyncPointAfterStartupRecoveryLockAsync(analysisId);
                }

                await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

                // Повторно проверяем состояние задачи в БД под эксклюзивной блокировкой.
                int? currentStatus = null;
                Guid? currentToken = null;
                await using (var readCommand = connection.CreateCommand())
                {
                    readCommand.Transaction = transaction;
                    readCommand.CommandTimeout = 10;
                    readCommand.CommandText = """
                        SELECT "AnalysisStatusId", "ExecutionToken"
                        FROM "Analyses"
                        WHERE "Id" = @id;
                        """;
                    readCommand.Parameters.AddWithValue("id", analysisId);

                    await using var reader = await readCommand.ExecuteReaderAsync(cancellationToken);
                    if (await reader.ReadAsync(cancellationToken))
                    {
                        currentStatus = reader.GetInt32(0);
                        currentToken = reader.IsDBNull(1) ? null : reader.GetGuid(1);
                    }
                }

                if (currentStatus != (int)AnalysisStatus.Running || currentToken != executionToken)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return false;
                }

                int affected;
                await using (var updateCommand = connection.CreateCommand())
                {
                    updateCommand.Transaction = transaction;
                    updateCommand.CommandTimeout = 10;
                    updateCommand.CommandText = """
                        UPDATE "Analyses"
                        SET "AnalysisStatusId" = 3,
                            "CompletedAt" = clock_timestamp(),
                            "LeaseExpiration" = NULL,
                            "ErrorMessage" = @errorMessage
                        WHERE "Id" = @id
                          AND "ExecutionToken" = @token
                          AND "AnalysisStatusId" = 1;
                        """;
                    updateCommand.Parameters.Add(new NpgsqlParameter("id", NpgsqlDbType.Integer) { Value = analysisId });
                    updateCommand.Parameters.Add(new NpgsqlParameter("token", NpgsqlDbType.Uuid) { Value = executionToken });
                    updateCommand.Parameters.Add(new NpgsqlParameter("errorMessage", NpgsqlDbType.Text) { Value = errorMessage });

                    affected = await updateCommand.ExecuteNonQueryAsync(cancellationToken);
                }

                if (affected == 0)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    return false;
                }

                await using (var txContext = CreateGuardDbContext(connection))
                {
                    await txContext.Database.UseTransactionAsync(transaction, cancellationToken);
                    await EnqueueTerminalNotificationAsync(
                        txContext,
                        analysisId,
                        AnalysisStatus.Failed,
                        [],
                        cancellationToken);
                }

                await transaction.CommitAsync(cancellationToken);

                var local = context.Analyses.Local.FirstOrDefault(a => a.Id == analysisId);
                if (local != null)
                {
                    local.Status = AnalysisStatus.Failed;
                    local.CompletedAt = now;
                    local.LeaseExpiration = null;
                    local.ErrorMessage = errorMessage;
                }

                return true;
            }
            finally
            {
                await ReleaseExclusiveStartupLockAsync(
                    connection,
                    analysisId,
                    lockAttemptStarted,
                    lockAttemptCompleted,
                    postgresLockAcquired);
            }
        }
        else
        {
            await using var transaction = context.Database.IsRelational()
                ? await context.Database.BeginTransactionAsync(cancellationToken)
                : null;

            var affected = await context.Analyses
                .Where(a => a.Id == analysisId &&
                            a.ExecutionToken == executionToken &&
                            a.Status == AnalysisStatus.Running)
                .ExecuteUpdateAsync(setter => setter
                    .SetProperty(a => a.Status, AnalysisStatus.Failed)
                    .SetProperty(a => a.CompletedAt, now)
                    .SetProperty(a => a.LeaseExpiration, (DateTime?)null)
                    .SetProperty(a => a.ErrorMessage, errorMessage),
                    cancellationToken);

            if (affected == 0)
            {
                if (transaction != null)
                {
                    await transaction.RollbackAsync(cancellationToken);
                }

                return false;
            }

            await EnqueueTerminalNotificationAsync(
                context,
                analysisId,
                AnalysisStatus.Failed,
                [],
                cancellationToken);

            if (transaction != null)
            {
                try
                {
                    await transaction.CommitAsync(cancellationToken);
                }
                catch
                {
                    context.ChangeTracker.Clear();
                    throw;
                }
            }

            var local = context.Analyses.Local.FirstOrDefault(a => a.Id == analysisId);
            if (local != null)
            {
                local.Status = AnalysisStatus.Failed;
                local.CompletedAt = now;
                local.LeaseExpiration = null;
                local.ErrorMessage = errorMessage;
            }

            return true;
        }
    }

    private static async Task ReleaseExclusiveStartupLockAsync(
        NpgsqlConnection? connection,
        int analysisId,
        bool lockAttemptStarted,
        bool lockAttemptCompleted,
        bool postgresLockAcquired)
    {
        if (connection == null)
        {
            return;
        }

        try
        {
            var mustClearPool = lockAttemptStarted && !lockAttemptCompleted;

            if (postgresLockAcquired)
            {
                if (connection.State == ConnectionState.Open)
                {
                    try
                    {
                        await using var unlockCommand = connection.CreateCommand();
                        unlockCommand.CommandTimeout = 10;
                        unlockCommand.CommandText = """
                            SELECT pg_advisory_unlock(
                                hashtext('netscope_analysis_workspace'),
                                @analysisId);
                            """;
                        unlockCommand.Parameters.AddWithValue("analysisId", analysisId);
                        await unlockCommand.ExecuteScalarAsync(CancellationToken.None);
                    }
                    catch
                    {
                        mustClearPool = true;
                    }
                }
                else
                {
                    mustClearPool = true;
                }
            }

            if (mustClearPool)
            {
                try
                {
                    NpgsqlConnection.ClearPool(connection);
                }
                catch
                {
                }
            }
        }
        finally
        {
            try
            {
                await connection.DisposeAsync();
            }
            catch
            {
            }
        }
    }

    public async Task<bool> ScheduleRetryAsync(
        int analysisId,
        Guid executionToken,
        DateTime nextAttemptAt,
        string errorMessage,
        IAnalysisLeaseGuard guard,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(guard);

        if (!guard.IsAcquired)
        {
            return false;
        }

        var now = DateTime.UtcNow;

        if (context.Database.IsNpgsql())
        {
            if (guard.Connection is not NpgsqlConnection guardConnection || guardConnection.State != ConnectionState.Open)
            {
                return false;
            }

            await using var guardContext = CreateGuardDbContext(guardConnection);

            var pId = new NpgsqlParameter("id", NpgsqlDbType.Integer) { Value = analysisId };
            var pToken = new NpgsqlParameter("token", NpgsqlDbType.Uuid) { Value = executionToken };
            var pNextAttempt = new NpgsqlParameter("nextAttemptAt", NpgsqlDbType.TimestampTz) { Value = nextAttemptAt };
            var pError = new NpgsqlParameter("errorMessage", NpgsqlDbType.Text) { Value = errorMessage };

            const string sql = """
                UPDATE "Analyses"
                SET "AnalysisStatusId" = 0,
                    "ExecutionToken" = NULL,
                    "LeaseExpiration" = NULL,
                    "NextAttemptAt" = @nextAttemptAt,
                    "ErrorMessage" = @errorMessage
                WHERE "Id" = @id
                  AND "ExecutionToken" = @token
                  AND "AnalysisStatusId" = 1
                  AND "LeaseExpiration" >= clock_timestamp()
                  AND EXISTS (
                      SELECT 1 FROM pg_locks
                      WHERE locktype = 'advisory'
                        AND classid = hashtext('netscope_analysis_workspace')
                        AND objid = @id
                        AND objsubid = 2
                        AND pid = pg_backend_pid()
                        AND mode = 'ShareLock'
                        AND granted = true
                  )
                """;

            var affected = await guardContext.Database.ExecuteSqlRawAsync(sql, [pId, pToken, pNextAttempt, pError], cancellationToken);
            if (affected == 0)
            {
                return false;
            }

            var local = context.Analyses.Local.FirstOrDefault(a => a.Id == analysisId);
            if (local != null)
            {
                local.Status = AnalysisStatus.Pending;
                local.ExecutionToken = null;
                local.LeaseExpiration = null;
                local.NextAttemptAt = nextAttemptAt;
                local.ErrorMessage = errorMessage;
            }

            return true;
        }
        else
        {
            var affected = await context.Analyses
                .Where(a => a.Id == analysisId &&
                            a.ExecutionToken == executionToken &&
                            a.Status == AnalysisStatus.Running &&
                            a.LeaseExpiration != null && a.LeaseExpiration >= now)
                .ExecuteUpdateAsync(setter => setter
                    .SetProperty(a => a.Status, AnalysisStatus.Pending)
                    .SetProperty(a => a.ExecutionToken, (Guid?)null)
                    .SetProperty(a => a.LeaseExpiration, (DateTime?)null)
                    .SetProperty(a => a.NextAttemptAt, nextAttemptAt)
                    .SetProperty(a => a.ErrorMessage, errorMessage),
                    cancellationToken);

            if (affected == 0)
            {
                return false;
            }

            var local = context.Analyses.Local.FirstOrDefault(a => a.Id == analysisId);
            if (local != null)
            {
                local.Status = AnalysisStatus.Pending;
                local.ExecutionToken = null;
                local.LeaseExpiration = null;
                local.NextAttemptAt = nextAttemptAt;
                local.ErrorMessage = errorMessage;
            }

            return true;
        }
    }

    private sealed class NpgsqlAnalysisRepositoryTransaction(IDbContextTransaction transaction, AppDbContext context) : IAnalysisRepositoryTransaction
    {
        private bool _completed;

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                await transaction.CommitAsync(cancellationToken);
            }
            catch
            {
                context.ChangeTracker.Clear();
                throw;
            }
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

    public async Task<IReadOnlyList<AnalysisRule>> GetAllRulesAsync(CancellationToken cancellationToken = default)
        => await context.AnalysisRules.AsNoTracking().ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ProjectRuleSetting>> GetProjectRuleSettingsAsync(int projectId, CancellationToken cancellationToken = default)
        => await context.ProjectRuleSettings.AsNoTracking().Where(s => s.ProjectId == projectId).ToListAsync(cancellationToken);

    private sealed class InMemoryAnalysisRepositoryTransaction(SemaphoreSlim semaphore, IDbContextTransaction? transaction, AppDbContext context) : IAnalysisRepositoryTransaction
    {
        private bool _completed;
        private int _disposed;

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            if (transaction != null)
            {
                try
                {
                    await transaction.CommitAsync(cancellationToken);
                }
                catch
                {
                    context.ChangeTracker.Clear();
                    throw;
                }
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

    private async Task EnqueueTerminalNotificationAsync(
        AppDbContext dbContext,
        int analysisId,
        AnalysisStatus terminalStatus,
        IReadOnlyList<AnalysisResult> completedResults,
        CancellationToken cancellationToken)
    {
        var analysisInfo = await dbContext.Analyses
            .AsNoTracking()
            .Where(a => a.Id == analysisId)
            .Select(a => new
            {
                a.Id,
                a.CommitId,
                a.Commit.CommitHash,
                ProjectId = a.Commit.Project.Id,
                ProjectName = a.Commit.Project.Name,
                OwnerId = a.Commit.Project.OwnerId,
                a.CompletedAt,
                a.ErrorMessage
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (analysisInfo == null)
        {
            return;
        }

        if (dbContext.Database.IsNpgsql())
        {
            var pOwnerId = new NpgsqlParameter("ownerId", NpgsqlDbType.Integer) { Value = analysisInfo.OwnerId };
            await dbContext.Database.ExecuteSqlRawAsync(
                "SELECT pg_advisory_xact_lock(hashtext('bot_user_sync'), @ownerId);",
                [pOwnerId],
                cancellationToken);
        }

        var botAccount = await dbContext.BotAccounts
            .AsNoTracking()
            .Where(account => account.UserId == analysisInfo.OwnerId && account.IsNotificationsEnabled)
            .Select(account => new { account.Id })
            .FirstOrDefaultAsync(cancellationToken);

        if (botAccount == null)
        {
            return;
        }

        var utcNow = DateTime.UtcNow;
        var completedAtUtc = DateTime.SpecifyKind(analysisInfo.CompletedAt ?? utcNow, DateTimeKind.Utc);

        BotNotificationType notificationType;
        string payload;

        if (terminalStatus == AnalysisStatus.Completed)
        {
            notificationType = BotNotificationType.AnalysisCompleted;
            payload = BotNotificationPayloadBuilder.BuildCompletedPayload(
                analysisInfo.Id,
                analysisInfo.CommitId,
                analysisInfo.CommitHash,
                analysisInfo.ProjectId,
                analysisInfo.ProjectName,
                completedAtUtc,
                completedResults);
        }
        else
        {
            notificationType = BotNotificationType.AnalysisFailed;
            payload = BotNotificationPayloadBuilder.BuildFailedPayload(
                analysisInfo.Id,
                analysisInfo.CommitId,
                analysisInfo.CommitHash,
                analysisInfo.ProjectId,
                analysisInfo.ProjectName,
                completedAtUtc,
                analysisInfo.ErrorMessage);
        }

        if (SyncPointBeforeBotNotificationInsertAsync != null)
        {
            await SyncPointBeforeBotNotificationInsertAsync(analysisId);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var notification = new BotNotification
        {
            UserId = analysisInfo.OwnerId,
            BotAccountId = botAccount.Id,
            NotificationType = notificationType,
            Payload = payload,
            Status = BotNotificationStatus.Pending,
            Attempts = 0,
            CreatedAt = utcNow,
            NextAttemptAt = utcNow
        };

        dbContext.BotNotifications.Add(notification);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            dbContext.Entry(notification).State = EntityState.Detached;
            throw;
        }
    }

    public async Task<AnalysisDeleteOutcome> DeleteTerminalAsync(
        int analysisId,
        int? projectId = null,
        CancellationToken cancellationToken = default)
    {
        var existing = await context.Analyses
            .AsNoTracking()
            .Where(a => a.Id == analysisId && (!projectId.HasValue || a.Commit.ProjectId == projectId.Value))
            .Select(a => new { a.Id, a.Status })
            .FirstOrDefaultAsync(cancellationToken);

        if (existing is null)
        {
            return AnalysisDeleteOutcome.NotFound;
        }

        if (existing.Status is not (AnalysisStatus.Completed or AnalysisStatus.Failed))
        {
            return AnalysisDeleteOutcome.InProgress;
        }

        int affected;
        if (context.Database.IsNpgsql())
        {
            var pId = new NpgsqlParameter("id", NpgsqlDbType.Integer) { Value = analysisId };

            if (projectId.HasValue)
            {
                var pProjectId = new NpgsqlParameter("projectId", NpgsqlDbType.Integer) { Value = projectId.Value };
                const string sqlWithProject = """
                    DELETE FROM "Analyses"
                    WHERE "Id" = @id
                      AND "AnalysisStatusId" IN (2, 3)
                      AND EXISTS (
                          SELECT 1 FROM "Commits"
                          WHERE "Commits"."Id" = "Analyses"."CommitId"
                            AND "Commits"."ProjectId" = @projectId
                      )
                      AND NOT EXISTS (
                          SELECT 1 FROM pg_locks
                          WHERE locktype = 'advisory'
                            AND classid = hashtext('netscope_analysis_workspace')
                            AND objid = "Analyses"."Id"
                            AND objsubid = 2
                            AND granted = true
                      );
                    """;
                affected = await context.Database.ExecuteSqlRawAsync(sqlWithProject, [pId, pProjectId], cancellationToken);
            }
            else
            {
                const string sql = """
                    DELETE FROM "Analyses"
                    WHERE "Id" = @id
                      AND "AnalysisStatusId" IN (2, 3)
                      AND NOT EXISTS (
                          SELECT 1 FROM pg_locks
                          WHERE locktype = 'advisory'
                            AND classid = hashtext('netscope_analysis_workspace')
                            AND objid = "Analyses"."Id"
                            AND objsubid = 2
                            AND granted = true
                      );
                    """;
                affected = await context.Database.ExecuteSqlRawAsync(sql, [pId], cancellationToken);
            }
        }
        else
        {
            affected = await context.Analyses
                .Where(a =>
                    a.Id == analysisId &&
                    (!projectId.HasValue || a.Commit.ProjectId == projectId.Value) &&
                    (a.Status == AnalysisStatus.Completed || a.Status == AnalysisStatus.Failed))
                .ExecuteDeleteAsync(cancellationToken);
        }

        if (affected > 0)
        {
            return AnalysisDeleteOutcome.Deleted;
        }

        var stillExists = await context.Analyses
            .AsNoTracking()
            .AnyAsync(a => a.Id == analysisId && (!projectId.HasValue || a.Commit.ProjectId == projectId.Value), cancellationToken);

        return stillExists ? AnalysisDeleteOutcome.InProgress : AnalysisDeleteOutcome.NotFound;
    }

    public async Task<int> DeleteFailedByProjectAsync(
        int projectId,
        CancellationToken cancellationToken = default)
    {
        if (context.Database.IsNpgsql())
        {
            var pProjectId = new NpgsqlParameter("projectId", NpgsqlDbType.Integer) { Value = projectId };
            const string sql = """
                DELETE FROM "Analyses"
                WHERE "AnalysisStatusId" = 3
                  AND EXISTS (
                      SELECT 1 FROM "Commits"
                      WHERE "Commits"."Id" = "Analyses"."CommitId"
                        AND "Commits"."ProjectId" = @projectId
                  )
                  AND NOT EXISTS (
                      SELECT 1 FROM pg_locks
                      WHERE locktype = 'advisory'
                        AND classid = hashtext('netscope_analysis_workspace')
                        AND objid = "Analyses"."Id"
                        AND objsubid = 2
                        AND granted = true
                  );
                """;
            return await context.Database.ExecuteSqlRawAsync(sql, [pProjectId], cancellationToken);
        }

        return await context.Analyses
            .Where(a => a.Commit.ProjectId == projectId && a.Status == AnalysisStatus.Failed)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
