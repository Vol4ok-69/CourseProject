using NetScope.Backend.Infrastructure.Storage;
using System.Data;
using NetScope.Analyzers.DatabaseAnalyzer.Runner;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using NetScope.Backend.Infrastructure.Repository;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using NetScope.Backend.Application.Interfaces;
using Moq;

namespace NetScope.Backend.Tests.Integration;

/// <summary>
/// �������� �������������� ����� PostgreSQL session-level advisory locks (TD-003).
/// ����������� ������ ��������� ���������� PostgreSQL 17 (Testcontainers).
/// </summary>
public sealed class PostgreSqlAdvisoryLockIntegrationTests : IClassFixture<PostgreSqlFixture>, IAsyncLifetime
{
    private readonly PostgreSqlFixture fixture;
    private readonly string _testStorageRoot;
    private readonly WorkspaceFileLockProvider _fileLockProvider;

    public PostgreSqlAdvisoryLockIntegrationTests(PostgreSqlFixture fixture)
    {
        this.fixture = fixture;
        _testStorageRoot = Path.Combine(Path.GetTempPath(), "test_advisory_locks_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testStorageRoot);
        _fileLockProvider = new WorkspaceFileLockProvider(_testStorageRoot);
    }

    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync()
    {
        try
        {
            if (Directory.Exists(_testStorageRoot))
            {
                Directory.Delete(_testStorageRoot, recursive: true);
            }
        }
        catch
        {
        }
        return Task.CompletedTask;
    }

    private async Task<Analysis> CreateTestAnalysisAsync(AnalysisStatus status, Guid token, DateTime? leaseExpiration = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(fixture.ConnectionString)
            .Options;

        await using var context = new AppDbContext(options);

        // ������� ������������ � ������ ��� ������� ������ �������
        var user = new User
        {
            Username = $"user_{Guid.NewGuid():N}"[..16],
            PasswordHash = "hash",
            RoleId = 2
        };
        context.Users.Add(user);
        await context.SaveChangesAsync();

        var project = new Project
        {
            Name = "TestProject",
            RepoUrl = "https://github.com/test/repo",
            OwnerId = user.Id
        };
        context.Projects.Add(project);
        await context.SaveChangesAsync();

        var commit = new Commit
        {
            GitHubUrl = "https://github.com/org/repo/commit/test",
            ProjectId = project.Id,
            CommitHash = Guid.NewGuid().ToString("N"),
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
            ExecutionToken = token,
            LeaseExpiration = leaseExpiration
        };
        context.Analyses.Add(analysis);
        await context.SaveChangesAsync();

        return analysis;
    }

    [Fact]
    public async Task AdvisoryLock_FirstWorker_AcquiresSuccessfully()
    {
        var token = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token, DateTime.UtcNow.AddMinutes(5));

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);

        await using var guard = await provider.AcquireGuardAsync(analysis.Id, token);

        Assert.NotNull(guard);
        Assert.True(guard.IsAcquired, "First worker must successfully acquire advisory lock!");
        Assert.True(await guard.ValidateOwnershipAsync(), "Ownership validation must succeed!");
    }

    [Fact]
    public async Task LeaseGuard_ConcurrentValidateOwnershipCalls_DoNotThrowOperationInProgressAndAllSucceed()
    {
        var token = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token, DateTime.UtcNow.AddMinutes(5));

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);

        await using var guard = await provider.AcquireGuardAsync(analysis.Id, token);

        Assert.NotNull(guard);
        Assert.True(guard.IsAcquired);

        var workers = Enumerable.Range(0, 20).Select(_ => Task.Run(async () =>
        {
            for (var i = 0; i < 10; i++)
            {
                var isOwner = await guard.ValidateOwnershipAsync([(int)AnalysisStatus.Running]);
                Assert.True(isOwner);
            }
        }));

        await Task.WhenAll(workers);
    }

	[Fact]
	public async Task AdvisoryLock_FileLockProviderThrows_PostgreSqlLockIsReleased()
	{
		var token = Guid.NewGuid();
		var analysis = await CreateTestAnalysisAsync(
			AnalysisStatus.Running,
			token,
			DateTime.UtcNow.AddMinutes(5));

		var fileLockProviderMock = new Mock<IWorkspaceFileLockProvider>();

		fileLockProviderMock
			.Setup(provider => provider.TryAcquireShared(analysis.Id))
			.Throws(new IOException("Simulated file lock acquisition failure."));

		var provider = new PostgreSqlAnalysisLeaseGuardProvider(
			fixture.ConnectionString,
			fileLockProviderMock.Object);

		await Assert.ThrowsAsync<IOException>(
			() => provider.AcquireGuardAsync(analysis.Id, token));

		// ���������, ��� PostgreSQL �� ������� session-level advisory lock.
		await using var checkConnection = new NpgsqlConnection(fixture.ConnectionString);
		await checkConnection.OpenAsync();

		await using var command = checkConnection.CreateCommand();
		command.CommandText = """
			SELECT count(*)
			FROM pg_locks
			WHERE locktype = 'advisory'
			  AND classid = hashtext('netscope_analysis_workspace')
			  AND objid = @analysisId
			  AND objsubid = 2
			  AND granted = true;
			""";

		command.Parameters.AddWithValue("analysisId", analysis.Id);

		var lockCount = (long)(await command.ExecuteScalarAsync())!;

		Assert.Equal(
			0L,
			lockCount);
	}

    [Fact]
    public async Task AdvisoryLock_TwoWorkers_CanAcquireSharedLockForSameAnalysisId()
    {
        var token = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token, DateTime.UtcNow.AddMinutes(5));

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);

        var guard1 = await provider.AcquireGuardAsync(analysis.Id, token);
        var guard2 = await provider.AcquireGuardAsync(analysis.Id, token);

        Assert.NotNull(guard1);
        Assert.NotNull(guard2);
        Assert.True(guard1.IsAcquired, "Worker 1 must acquire shared advisory lock!");
        Assert.True(guard2.IsAcquired, "Worker 2 must also acquire shared advisory lock for the same AnalysisId!");
        Assert.True(await guard1.ValidateOwnershipAsync(), "Worker 1 ownership validation must succeed!");
        Assert.True(await guard2.ValidateOwnershipAsync(), "Worker 2 ownership validation must succeed!");

        // Cleaner �� ����� �������� PostgreSQL ExclusiveLock, ���� Worker ���������� SharedLock
        await using var cleanerConn = new NpgsqlConnection(fixture.ConnectionString);
        await cleanerConn.OpenAsync();

        await using (var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(hashtext('netscope_analysis_workspace'), @analysisId);", cleanerConn))
        {
            cmd.Parameters.AddWithValue("analysisId", analysis.Id);
            var cleanerLockAcquired = (bool)(await cmd.ExecuteScalarAsync())!;
            Assert.False(cleanerLockAcquired, "Cleaner must NOT acquire exclusive lock while workers hold shared lock!");
        }

        // ����� ������������ ����� Worker Cleaner ������ �������� PostgreSQL ExclusiveLock
        await guard1.DisposeAsync();
        await guard2.DisposeAsync();

        await using (var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(hashtext('netscope_analysis_workspace'), @analysisId);", cleanerConn))
        {
            cmd.Parameters.AddWithValue("analysisId", analysis.Id);
            var cleanerLockAcquired = (bool)(await cmd.ExecuteScalarAsync())!;
            Assert.True(cleanerLockAcquired, "Cleaner must acquire exclusive lock after both workers release shared locks!");
        }

        await using (var cmd = new NpgsqlCommand("SELECT pg_advisory_unlock(hashtext('netscope_analysis_workspace'), @analysisId);", cleanerConn))
        {
            cmd.Parameters.AddWithValue("analysisId", analysis.Id);
            await cmd.ExecuteScalarAsync();
        }
    }

    [Fact]
    public async Task AdvisoryLock_CleanerCannotAcquireExclusiveLock_WhileWorkerHoldsSharedLock()
    {
        var token = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token, DateTime.UtcNow.AddMinutes(5));

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);

        // 1. Worker ����������� shared lock ����� guard
        var guard = await provider.AcquireGuardAsync(analysis.Id, token);
        Assert.NotNull(guard);
        Assert.True(guard.IsAcquired, "Worker must acquire shared advisory lock!");

        // 2. ���������� �������� ��������� exclusive lock (SELECT pg_try_advisory_lock(...)) -> false
        await using var cleanerConn = new NpgsqlConnection(fixture.ConnectionString);
        await cleanerConn.OpenAsync();

        await using (var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(hashtext('netscope_analysis_workspace'), @analysisId);", cleanerConn))
        {
            cmd.Parameters.AddWithValue("analysisId", analysis.Id);
            var cleanerLockAcquired = (bool)(await cmd.ExecuteScalarAsync())!;
            Assert.False(cleanerLockAcquired, "Cleaner must NOT acquire exclusive lock while worker holds shared lock!");
        }

        // 3. Worker ����������� guard (await guard.DisposeAsync())
        await guard.DisposeAsync();

        // 4. ���������� �������� �������� ��������� exclusive lock -> true
        await using (var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(hashtext('netscope_analysis_workspace'), @analysisId);", cleanerConn))
        {
            cmd.Parameters.AddWithValue("analysisId", analysis.Id);
            var cleanerLockAcquired = (bool)(await cmd.ExecuteScalarAsync())!;
            Assert.True(cleanerLockAcquired, "Cleaner must successfully acquire exclusive lock after worker released shared lock!");
        }

        // 5. ���������� ����������� exclusive lock (SELECT pg_advisory_unlock(...))
        await using (var cmd = new NpgsqlCommand("SELECT pg_advisory_unlock(hashtext('netscope_analysis_workspace'), @analysisId);", cleanerConn))
        {
            cmd.Parameters.AddWithValue("analysisId", analysis.Id);
            var unlocked = (bool)(await cmd.ExecuteScalarAsync())!;
            Assert.True(unlocked, "Cleaner exclusive lock must be unlocked!");
        }
    }

    [Fact]
    public async Task AdvisoryLock_WorkerWithDifferentAnalysisId_AcquiresSuccessfully()
    {
        var token1 = Guid.NewGuid();
        var token2 = Guid.NewGuid();

        var analysis1 = await CreateTestAnalysisAsync(AnalysisStatus.Running, token1, DateTime.UtcNow.AddMinutes(5));
        var analysis2 = await CreateTestAnalysisAsync(AnalysisStatus.Running, token2, DateTime.UtcNow.AddMinutes(5));

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);

        // Worker 1 ����������� analysis1
        await using var guard1 = await provider.AcquireGuardAsync(analysis1.Id, token1);
        Assert.True(guard1.IsAcquired);

        // Worker 2 ����������� analysis2 (������ AnalysisId)
        await using var guard2 = await provider.AcquireGuardAsync(analysis2.Id, token2);

        Assert.NotNull(guard2);
        Assert.True(guard2.IsAcquired, "Worker with different AnalysisId must acquire its own lock successfully!");
    }

    [Fact]
    public async Task AdvisoryLock_AfterRelease_SecondWorkerCanAcquire()
    {
        var token1 = Guid.NewGuid();
        var token2 = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token1, DateTime.UtcNow.AddMinutes(5));

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);

        var guard1 = await provider.AcquireGuardAsync(analysis.Id, token1);
        Assert.True(guard1.IsAcquired);

        // ����������� guard1
        await guard1.DisposeAsync();

        // ��������� ����� � �� ��� �������� �������� ������ ������� 2
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(fixture.ConnectionString).Options;
        await using (var context = new AppDbContext(options))
        {
            var dbAnalysis = await context.Analyses.FindAsync(analysis.Id);
            dbAnalysis!.ExecutionToken = token2;
            await context.SaveChangesAsync();
        }

        // Worker 2 ������ ����� ������� ��������� ����������
        await using var guard2 = await provider.AcquireGuardAsync(analysis.Id, token2);

        Assert.True(guard2.IsAcquired, "Second worker must be able to acquire lock after first worker releases it!");
    }

    [Fact]
    public async Task AdvisoryLock_AfterConnectionDrop_FreedAutomaticallyByPostgreSql()
    {
        var token = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token, DateTime.UtcNow.AddMinutes(5));

        // ��������� ��������� ������ ���������� � ����������� advisory lock
        var rawConn = new NpgsqlConnection(fixture.ConnectionString);
        await rawConn.OpenAsync();
        var backendPid = rawConn.ProcessID;

        await using (var lockCmd = rawConn.CreateCommand())
        {
            lockCmd.CommandText = "SELECT pg_try_advisory_lock(hashtext('netscope_analysis_workspace'), @analysisId);";
            lockCmd.Parameters.AddWithValue("analysisId", analysis.Id);
            var locked = (bool)(await lockCmd.ExecuteScalarAsync())!;
            Assert.True(locked);
        }

        // ���������, ��� ������ ������ �� ����� �������� ����������
        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);
        var guardBlocked = await provider.AcquireGuardAsync(analysis.Id, token);
        Assert.False(guardBlocked.IsAcquired);
        await guardBlocked.DisposeAsync();

        // ��������� ����� ���������� ������� ������� (Kill/Close ����� pg_terminate_backend)
        await using (var killerConn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await killerConn.OpenAsync();
            await using var killCmd = killerConn.CreateCommand();
            killCmd.CommandText = "SELECT pg_terminate_backend(@pid);";
            killCmd.Parameters.AddWithValue("pid", backendPid);
            await killCmd.ExecuteScalarAsync();
        }

        try
        {
            await rawConn.CloseAsync();
            await rawConn.DisposeAsync();
        }
        catch
        {
            // ���������� ��������� �� ������� �������
        }

        NpgsqlConnection.ClearPool(rawConn);

        // ���� ������� PostgreSQL ��������� ����� �� ������������ �������� ������
        for (var i = 0; i < 20; i++)
        {
            await using var probeGuard = await provider.AcquireGuardAsync(analysis.Id, token);
            if (probeGuard.IsAcquired)
            {
                break;
            }
            await Task.Delay(50);
        }

        // � PostgreSQL ����� �������� ������ advisory lock ������������� ����������
        await using var guardAfterDrop = await provider.AcquireGuardAsync(analysis.Id, token);
        Assert.True(guardAfterDrop.IsAcquired, "PostgreSQL must automatically release advisory lock when connection drops!");
    }

    [Fact]
    public async Task AdvisoryLock_ConnectionWithActiveLock_HeldInPgLocks()
    {
        var token = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token, DateTime.UtcNow.AddMinutes(5));

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);

        await using var guard = await provider.AcquireGuardAsync(analysis.Id, token);
        Assert.True(guard.IsAcquired);

        // ��������� ������� �������� ���������� � ��������� ������������� pg_locks
        await using var checkConn = new NpgsqlConnection(fixture.ConnectionString);
        await checkConn.OpenAsync();

        await using var cmd = checkConn.CreateCommand();
        cmd.CommandText = """
            SELECT count(*)
            FROM pg_locks
            WHERE locktype = 'advisory'
              AND classid = hashtext('netscope_analysis_workspace')
              AND objid = @analysisId
              AND granted = true;
            """;
        cmd.Parameters.AddWithValue("analysisId", analysis.Id);

        var lockCount = (long)(await cmd.ExecuteScalarAsync())!;
        Assert.Equal(1L, lockCount);
    }

    [Fact]
    public async Task AdvisoryLock_ConnectionWithActiveLock_NotPrematurelyReturnedToPool()
    {
        var token = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token, DateTime.UtcNow.AddMinutes(5));

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);

        var guard = await provider.AcquireGuardAsync(analysis.Id, token);
        Assert.True(guard.IsAcquired);

        // ���������, ��� ���������� ������������ � pg_locks
        await using (var checkConn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await checkConn.OpenAsync();
            await using var cmd = checkConn.CreateCommand();
            cmd.CommandText = """
                SELECT count(*) FROM pg_locks
                WHERE locktype = 'advisory'
                  AND classid = hashtext('netscope_analysis_workspace')
                  AND objid = @analysisId
                  AND granted = true;
                """;
            cmd.Parameters.AddWithValue("analysisId", analysis.Id);
            var count = (long)(await cmd.ExecuteScalarAsync())!;
            Assert.Equal(1L, count);
        }

        // ��������� ��������� ��������� ��������
        Assert.True(await guard.ValidateOwnershipAsync());

        // ����������� guard (������ ����� ���������� ������ ��������� � ���������� �������)
        await guard.DisposeAsync();

        // ���������, ��� ���������� ������������� ����� � pg_locks
        await using (var checkConn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await checkConn.OpenAsync();
            await using var cmd = checkConn.CreateCommand();
            cmd.CommandText = """
                SELECT count(*) FROM pg_locks
                WHERE locktype = 'advisory'
                  AND classid = hashtext('netscope_analysis_workspace')
                  AND objid = @analysisId
                  AND granted = true;
                """;
            cmd.Parameters.AddWithValue("analysisId", analysis.Id);
            var count = (long)(await cmd.ExecuteScalarAsync())!;
            Assert.Equal(0L, count);
        }
    }

    [Fact]
    public async Task LeaseGuard_ValidateOwnership_DetectsTokenChangeInDatabase()
    {
        var token1 = Guid.NewGuid();
        var token2 = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token1, DateTime.UtcNow.AddMinutes(5));

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);

        await using var guard = await provider.AcquireGuardAsync(analysis.Id, token1);
        Assert.True(guard.IsAcquired);
        Assert.True(await guard.ValidateOwnershipAsync());

        // ������ �������/������ ������� ExecutionToken � ��
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(fixture.ConnectionString).Options;
        await using (var context = new AppDbContext(options))
        {
            var dbAnalysis = await context.Analyses.FindAsync(analysis.Id);
            dbAnalysis!.ExecutionToken = token2;
            await context.SaveChangesAsync();
        }

        // ValidateOwnershipAsync ������� ���������� ����� ������ ����� �������� ������
        var isStillOwner = await guard.ValidateOwnershipAsync();
        Assert.False(isStillOwner, "ValidateOwnershipAsync must return false when ExecutionToken changes in DB!");
    }

    [Fact]
    public async Task Queue_TryAcquireNextPendingOrStale_DoesNotStealTask_WhileAdvisoryLockHeld()
    {
        // ��������: ������ �� �������� Running � ��Ҩ���� ������� (LeaseExpiration < now)
        // �� ������ ��-�������� ��� � ���������� advisory lock �� ������� ����������.
        var token = Guid.NewGuid();
        var expiredLease = DateTime.UtcNow.AddMinutes(-5);
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token, expiredLease);

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);

        // ������ ���������� ����������
        await using var guard = await provider.AcquireGuardAsync(analysis.Id, token);
        Assert.True(guard.IsAcquired);

        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(fixture.ConnectionString).Options;
        await using var context = new AppDbContext(options);
        var repository = new AnalysisRepository(context);

        // ������� �������� ������� ������� ������
        var stolenCandidate = await repository.TryAcquireNextPendingOrStaleAsync(TimeSpan.FromMinutes(2));

        // ������� �� ������ ������� ������, ���� ������������ �������� advisory lock!
        Assert.Null(stolenCandidate);

        // ����� ���� ��� ������ ��������� ������ � ��������� ���:
        await guard.DisposeAsync();

        // ������ ������ ����� ���� ��������� ����������� ��� ��������
        var acquiredAfterRelease = await repository.TryAcquireNextPendingOrStaleAsync(TimeSpan.FromMinutes(2));
        Assert.NotNull(acquiredAfterRelease);
        Assert.Equal(analysis.Id, acquiredAfterRelease.Id);
    }

    [Fact]
    public async Task ScenarioA_ConcurrentQueueAcquisition_OnlyOneWorkerWins_AndChangesToken()
    {
        // ������� ������������ ������ �� �������� Pending
        var pendingAnalysis = await CreateTestAnalysisAsync(AnalysisStatus.Pending, Guid.NewGuid(), null);

        using var barrier = new Barrier(2);

        Task<Analysis?> WorkerAttemptAsync()
        {
            return Task.Run(async () =>
            {
                var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(fixture.ConnectionString).Options;
                await using var context = new AppDbContext(options);
                var repo = new AnalysisRepository(context);

                barrier.SignalAndWait(TimeSpan.FromSeconds(5));
                return await repo.TryAcquireNextPendingOrStaleAsync(TimeSpan.FromMinutes(2));
            });
        }

        var taskA = WorkerAttemptAsync();
        var taskB = WorkerAttemptAsync();

        var results = await Task.WhenAll(taskA, taskB);

        var winner = results.SingleOrDefault(r => r != null);
        var loser = results.SingleOrDefault(r => r == null);

        Assert.NotNull(winner);
        Assert.Null(loser);
        Assert.Equal(pendingAnalysis.Id, winner.Id);
        Assert.Equal(AnalysisStatus.Running, winner.Status);
        Assert.NotNull(winner.ExecutionToken);

        // ��������� � ��: ����� ������������� ������ ����������
        var verifyOptions = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(fixture.ConnectionString).Options;
        await using var verifyContext = new AppDbContext(verifyOptions);
        var dbAnalysis = await verifyContext.Analyses.FindAsync(pendingAnalysis.Id);

        Assert.NotNull(dbAnalysis);
        Assert.Equal(winner.ExecutionToken, dbAnalysis.ExecutionToken);
        Assert.Equal(AnalysisStatus.Running, dbAnalysis.Status);
    }

    [Fact]
    public async Task ScenarioB_ExpiredLease_WhileAdvisoryLockHeld_WorkerBCannotStealTask_AndWorkerARetainsOwnership()
    {
        var tokenA = Guid.NewGuid();
        var expiredLease = DateTime.UtcNow.AddMinutes(-10); // ������������ ������
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, tokenA, expiredLease);

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);

        // Worker A ���������� session-level advisory lock
        await using var guardA = await provider.AcquireGuardAsync(analysis.Id, tokenA);
        Assert.True(guardA.IsAcquired);

        // Worker B �������� ��������� ������ �� ������� ��� stale
        var optionsB = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(fixture.ConnectionString).Options;
        await using var contextB = new AppDbContext(optionsB);
        var repoB = new AnalysisRepository(contextB);

        var stolenTask = await repoB.TryAcquireNextPendingOrStaleAsync(TimeSpan.FromMinutes(2));

        // Worker B �� ����� ����������� ������
        Assert.Null(stolenTask);

        // � �� ����� �� ���������
        await using var verifyContext = new AppDbContext(optionsB);
        var dbAnalysis = await verifyContext.Analyses.FindAsync(analysis.Id);
        Assert.NotNull(dbAnalysis);
        Assert.Equal(tokenA, dbAnalysis.ExecutionToken);

        // Worker A ��������� ����������� ��������
        Assert.True(await guardA.ValidateOwnershipAsync());
    }

    [Fact]
    public async Task ScenarioC_ConnectionLoss_ReleasesAdvisoryLock_WorkerACannotProceed_WorkerBCanAcquire()
    {
        var tokenA = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, tokenA, DateTime.UtcNow.AddMinutes(5));

        // Worker A ��������� ���������� ���������� � �����������
        var rawConnA = new NpgsqlConnection(fixture.ConnectionString);
        await rawConnA.OpenAsync();
        var backendPidA = rawConnA.ProcessID;

        await using (var lockCmd = rawConnA.CreateCommand())
        {
            lockCmd.CommandText = "SELECT pg_try_advisory_lock(hashtext('netscope_analysis_workspace'), @analysisId);";
            lockCmd.Parameters.AddWithValue("analysisId", analysis.Id);
            Assert.True((bool)(await lockCmd.ExecuteScalarAsync())!);
        }

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);

        // Worker B ���� �� ����� �������� ����������
        var guardBBlocked = await provider.AcquireGuardAsync(analysis.Id, Guid.NewGuid());
        Assert.False(guardBBlocked.IsAcquired);
        await guardBBlocked.DisposeAsync();

        // ������������� ��������� ���������� Worker A (��������� kill ������)
        await using (var killerConn = new NpgsqlConnection(fixture.ConnectionString))
        {
            await killerConn.OpenAsync();
            await using var killCmd = killerConn.CreateCommand();
            killCmd.CommandText = "SELECT pg_terminate_backend(@pid);";
            killCmd.Parameters.AddWithValue("pid", backendPidA);
            await killCmd.ExecuteScalarAsync();
        }

        try
        {
            await rawConnA.CloseAsync();
            await rawConnA.DisposeAsync();
        }
        catch { }

        NpgsqlConnection.ClearPool(rawConnA);

        // Worker A ������ �� ����� ��������� ���������� �������� (���������� ���������)
        var guardAAfterDrop = new PostgreSqlAnalysisLeaseGuard(analysis.Id, tokenA, isAcquired: true, rawConnA, workspaceFileLock: null);
        Assert.False(await guardAAfterDrop.ValidateOwnershipAsync());

        // ������ ������ stale � ��
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(fixture.ConnectionString).Options;
        await using (var ctx = new AppDbContext(options))
        {
            var dbAnalysis = await ctx.Analyses.FindAsync(analysis.Id);
            dbAnalysis!.LeaseExpiration = DateTime.UtcNow.AddMinutes(-1);
            await ctx.SaveChangesAsync();
        }

        // Worker B ������ ����� �������� ������ �� �������
        await using (var ctxB = new AppDbContext(options))
        {
            var repoB = new AnalysisRepository(ctxB);
            var acquiredByB = await repoB.TryAcquireNextPendingOrStaleAsync(TimeSpan.FromMinutes(2));

            Assert.NotNull(acquiredByB);
            Assert.Equal(analysis.Id, acquiredByB.Id);
            Assert.NotEqual(tokenA, acquiredByB.ExecutionToken);

            // Worker B ����� ��������� workspace guard � ����� �������
            await using var guardB = await provider.AcquireGuardAsync(analysis.Id, acquiredByB.ExecutionToken!.Value);
            Assert.True(guardB.IsAcquired);
            Assert.True(await guardB.ValidateOwnershipAsync());
        }
    }

    [Fact]
    public async Task ScenarioD_IndependentTasks_CanExecuteConcurrentlyWithoutInterference()
    {
        var token1 = Guid.NewGuid();
        var token2 = Guid.NewGuid();
        var analysis1 = await CreateTestAnalysisAsync(AnalysisStatus.Running, token1, DateTime.UtcNow.AddMinutes(5));
        var analysis2 = await CreateTestAnalysisAsync(AnalysisStatus.Running, token2, DateTime.UtcNow.AddMinutes(5));

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);

        await using var guard1 = await provider.AcquireGuardAsync(analysis1.Id, token1);
        await using var guard2 = await provider.AcquireGuardAsync(analysis2.Id, token2);

        Assert.True(guard1.IsAcquired);
        Assert.True(guard2.IsAcquired);

        // ������������� ��������� ����������� �����
        var validate1 = guard1.ValidateOwnershipAsync();
        var validate2 = guard2.ValidateOwnershipAsync();

        var results = await Task.WhenAll(validate1, validate2);

        Assert.True(results[0]);
        Assert.True(results[1]);
    }

    [Fact]
    public async Task ScenarioE_CompletionAndSaving_ProtectedAgainstInterference_OnlyValidTokenSaved()
    {
        var tokenA = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, tokenA, DateTime.UtcNow.AddMinutes(5));

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);

        // Worker A ���������� guard �� ����� �������
        var guardA = await provider.AcquireGuardAsync(analysis.Id, tokenA);
        Assert.True(guardA.IsAcquired);

        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(fixture.ConnectionString).Options;

        // ������� ��������� ������ � �������� ������� (Worker B / impostor)
        await using (var ctxImpostor = new AppDbContext(options))
        {
            var repoImpostor = new AnalysisRepository(ctxImpostor);
            var impostorGuard = new FakeAnalysisLeaseGuard(analysis.Id, Guid.NewGuid());
            var completedWithWrongToken = await repoImpostor.CompleteAsync(
                analysis.Id,
                Guid.NewGuid(), // ����� �����
                [new AnalysisResult
                {
                    Rule = "TEST",
                    FilePath = "Test.cs",
                    LineNumber = 1,
                    Severity = Severity.Warning,
                    Message = "Fake",
                    RuleId = 1
                }],
                impostorGuard);

            Assert.False(completedWithWrongToken);
        }

        // Worker A ������ ��������� ���������� ����� CompleteAsync ��� ������� guardA
        var findings = new List<AnalysisResult>
        {
            new()
            {
                Rule = "DB01",
                FilePath = "User.cs",
                LineNumber = 10,
                Severity = Severity.Warning,
                Message = "Table has no primary key.",
                RuleId = 1
            }
        };

        await using (var ctxA = new AppDbContext(options))
        {
            var repoA = new AnalysisRepository(ctxA);
            var completed = await repoA.CompleteAsync(analysis.Id, tokenA, findings, guardA);
            Assert.True(completed);
        }

        // Worker A ��������� ������ � ����������� guard
        await guardA.DisposeAsync();

        // ���������, ��� ���������� ��������� � ��, � ������ ������� � Completed
        await using (var verifyCtx = new AppDbContext(options))
        {
            var dbAnalysis = await verifyCtx.Analyses
                .Include(a => a.Results)
                    .ThenInclude(r => r.AnalysisRule)
                .FirstOrDefaultAsync(a => a.Id == analysis.Id);

            Assert.NotNull(dbAnalysis);
            Assert.Equal(AnalysisStatus.Completed, dbAnalysis.Status);
            Assert.Null(dbAnalysis.LeaseExpiration);
            Assert.Single(dbAnalysis.Results);
            Assert.Equal("CSHARP001", dbAnalysis.Results.First().Rule);
        }
    }

    [Fact]
    public async Task AdvisoryLock_Contention_ReturnsNotAcquiredInSingleProviderAttempt()
    {
        var token = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token, DateTime.UtcNow.AddMinutes(5));

        using var exclusiveFileLock = _fileLockProvider.TryAcquireExclusive(analysis.Id);
        Assert.NotNull(exclusiveFileLock);

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);
        await using var guard = await provider.AcquireGuardAsync(analysis.Id, token);

        Assert.False(guard.IsAcquired);
        Assert.Equal(1, provider.AcquireAttemptCount);
        Assert.Equal(0, provider.PoolClearCount);
    }

    [Fact]
    public async Task AdvisoryLock_PermanentPostgresError_DoesNotRetryAndReleasesResources()
    {
        var builder = new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
        {
            Database = $"nonexistent_td003_{Guid.NewGuid():N}"
        };

        var fileLockProviderMock = new Mock<IWorkspaceFileLockProvider>();
        var provider = new PostgreSqlAnalysisLeaseGuardProvider(builder.ConnectionString, fileLockProviderMock.Object);

        var ex = await Assert.ThrowsAnyAsync<PostgresException>(
            () => provider.AcquireGuardAsync(9001, Guid.NewGuid()));

        Assert.Equal(PostgresErrorCodes.InvalidCatalogName, ex.SqlState);
        Assert.Equal(1, provider.AcquireAttemptCount);
        fileLockProviderMock.Verify(p => p.TryAcquireShared(It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task AdvisoryLock_AuthenticationAndConfigurationErrors_DoNotRetry()
    {
        // 1. ������ �������������� PostgreSQL (SQLSTATE 28P01 / 28000)
        var authBuilder = new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
        {
            Password = "invalid_td003_password"
        };

        var authProvider = new PostgreSqlAnalysisLeaseGuardProvider(authBuilder.ConnectionString, _fileLockProvider);
        var authEx = await Assert.ThrowsAnyAsync<PostgresException>(
            () => authProvider.AcquireGuardAsync(9002, Guid.NewGuid()));

        Assert.True(
            authEx.SqlState is PostgresErrorCodes.InvalidPassword or PostgresErrorCodes.InvalidAuthorizationSpecification,
            $"Unexpected auth SQLSTATE: {authEx.SqlState}");
        Assert.Equal(1, authProvider.AcquireAttemptCount);

        // 2. ������ ������������ ������ �����������
        var invalidConfigProvider = new PostgreSqlAnalysisLeaseGuardProvider("Host=", _fileLockProvider);
        await Assert.ThrowsAnyAsync<Exception>(
            () => invalidConfigProvider.AcquireGuardAsync(9003, Guid.NewGuid()));

        Assert.Equal(1, invalidConfigProvider.AcquireAttemptCount);
    }

    [Fact]
    public async Task AdvisoryLock_WhenLockStateIndeterminate_ClearsPoolReleasesResourcesAndDoesNotRetry()
    {
        var token = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token, DateTime.UtcNow.AddMinutes(5));

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider)
        {
            LockCommandExecutorAsync = async (connection, id, ct) =>
            {
                await using var cmd = connection.CreateCommand();
                cmd.CommandText = """
                    SELECT pg_try_advisory_lock_shared(
                        hashtext('netscope_analysis_workspace'),
                        @analysisId);
                    """;
                cmd.Parameters.AddWithValue("analysisId", id);
                await cmd.ExecuteScalarAsync(ct);

                // ���������� ���� ����� �������� lock-������� �� ������������� ���������� �����������
                throw new PostgresException(
                    "Simulated indeterminate advisory lock error",
                    "FATAL",
                    "FATAL",
                    PostgresErrorCodes.ConnectionException);
            }
        };

        await Assert.ThrowsAsync<PostgresException>(
            () => provider.AcquireGuardAsync(analysis.Id, token));

        Assert.Equal(1, provider.AcquireAttemptCount);
        Assert.Equal(1, provider.PoolClearCount);

        // �������� � PostgreSQL-���������� �� �������� ������������
        var verifyProvider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);
        await using var cleanGuard = await verifyProvider.AcquireGuardAsync(analysis.Id, token);
        Assert.True(cleanGuard.IsAcquired);
        Assert.True(await cleanGuard.ValidateOwnershipAsync());
    }

    [Fact]
    public async Task StartupRecovery_ScenarioA_WorkerHoldsSharedLock_BlocksRecoveryUntilReleased()
    {
        var token = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token, DateTime.UtcNow.AddMinutes(5));

        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);
        var guard = await provider.AcquireGuardAsync(analysis.Id, token);
        Assert.True(guard.IsAcquired);

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(fixture.ConnectionString)
            .Options;

        // ���� ������ ���������� shared lock, Startup Recovery �� ����� �������� exclusive lock � �� ������ ������
        await using (var recoveryCtx1 = new AppDbContext(options))
        {
            var repo1 = new AnalysisRepository(recoveryCtx1);
            var failedWhileLocked = await repo1.TryFailStartupWithoutGuardAsync(
                analysis.Id,
                token,
                "Should not fail while worker holds shared lock");
            Assert.False(failedWhileLocked);
        }

        await using (var checkCtx = new AppDbContext(options))
        {
            var row = await checkCtx.Analyses.AsNoTracking().SingleAsync(a => a.Id == analysis.Id);
            Assert.Equal(AnalysisStatus.Running, row.Status);
            Assert.Equal(token, row.ExecutionToken);
        }

        // ����� ������������ shared lock ��������� ������� Startup Recovery ������� ��������� ������ � Failed
        await guard.DisposeAsync();

        await using (var recoveryCtx2 = new AppDbContext(options))
        {
            var repo2 = new AnalysisRepository(recoveryCtx2);
            var failedAfterRelease = await repo2.TryFailStartupWithoutGuardAsync(
                analysis.Id,
                token,
                "Startup failed after shared lock released");
            Assert.True(failedAfterRelease);
        }

        await using (var verifyCtx = new AppDbContext(options))
        {
            var row = await verifyCtx.Analyses.AsNoTracking().SingleAsync(a => a.Id == analysis.Id);
            Assert.Equal(AnalysisStatus.Failed, row.Status);
            Assert.Null(row.LeaseExpiration);
            Assert.Equal("Startup failed after shared lock released", row.ErrorMessage);
        }

        Assert.Equal(0L, await CountWorkspaceAdvisoryLocksAsync(analysis.Id));
    }

    [Fact]
    public async Task StartupRecovery_ScenarioB_RecoveryHoldsExclusiveLock_BlocksWorkerThenWorkerSeesFailed()
    {
        var token = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token, DateTime.UtcNow.AddMinutes(5));

        var exclusiveLockAcquired = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowRecoveryToFinish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(fixture.ConnectionString)
            .Options;

        await using var recoveryCtx = new AppDbContext(options);
        var repo = new AnalysisRepository(recoveryCtx)
        {
            SyncPointAfterStartupRecoveryLockAsync = async _ =>
            {
                exclusiveLockAcquired.TrySetResult();
                await allowRecoveryToFinish.Task.WaitAsync(TimeSpan.FromSeconds(5));
            }
        };

        var recoveryTask = repo.TryFailStartupWithoutGuardAsync(
            analysis.Id,
            token,
            "Startup aborted under exclusive lock");

        await exclusiveLockAcquired.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // ���� Startup Recovery ���������� exclusive lock, ������ �� ����� �������� shared lock
        var provider = new PostgreSqlAnalysisLeaseGuardProvider(fixture.ConnectionString, _fileLockProvider);
        await using (var blockedGuard = await provider.AcquireGuardAsync(analysis.Id, token))
        {
            Assert.False(blockedGuard.IsAcquired);
        }

        // ��������� Startup Recovery ��������� UPDATE � ���������� exclusive lock
        allowRecoveryToFinish.TrySetResult();
        Assert.True(await recoveryTask);
        Assert.Equal(0L, await CountWorkspaceAdvisoryLocksAsync(analysis.Id));

        // ������ ������ ����� �������� lock, �� ������ ������� ������ Failed � ���������� �� ����������
        await using var workerGuard = await provider.AcquireGuardAsync(analysis.Id, token);
        Assert.True(workerGuard.IsAcquired);
        Assert.False(await workerGuard.ValidateOwnershipAsync([(int)AnalysisStatus.Running]));

        await using var checkCtx = new AppDbContext(options);
        var dbRow = await checkCtx.Analyses.AsNoTracking().SingleAsync(a => a.Id == analysis.Id);
        Assert.Equal(AnalysisStatus.Failed, dbRow.Status);
    }

    [Fact]
    public async Task StartupRecovery_ForeignTokenAndTerminalState_AreNotModified()
    {
        var actualToken = Guid.NewGuid();
        var foreignAttemptToken = Guid.NewGuid();
        var runningAnalysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, actualToken, DateTime.UtcNow.AddMinutes(5));

        var completedToken = Guid.NewGuid();
        var completedAnalysis = await CreateTestAnalysisAsync(AnalysisStatus.Completed, completedToken, null);

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(fixture.ConnectionString)
            .Options;

        await using (var ctx = new AppDbContext(options))
        {
            var repo = new AnalysisRepository(ctx);
            Assert.False(await repo.TryFailStartupWithoutGuardAsync(runningAnalysis.Id, foreignAttemptToken, "Foreign attempt"));
            Assert.False(await repo.TryFailStartupWithoutGuardAsync(completedAnalysis.Id, completedToken, "Already completed"));
        }

        await using (var verifyCtx = new AppDbContext(options))
        {
            var runningRow = await verifyCtx.Analyses.AsNoTracking().SingleAsync(a => a.Id == runningAnalysis.Id);
            Assert.Equal(AnalysisStatus.Running, runningRow.Status);
            Assert.Equal(actualToken, runningRow.ExecutionToken);

            var completedRow = await verifyCtx.Analyses.AsNoTracking().SingleAsync(a => a.Id == completedAnalysis.Id);
            Assert.Equal(AnalysisStatus.Completed, completedRow.Status);
            Assert.Equal(completedToken, completedRow.ExecutionToken);
        }

        Assert.Equal(0L, await CountWorkspaceAdvisoryLocksAsync(runningAnalysis.Id));
        Assert.Equal(0L, await CountWorkspaceAdvisoryLocksAsync(completedAnalysis.Id));
    }

    [Fact]
    public async Task StartupRecovery_WhenCancelled_ThrowsAndReleasesLocks()
    {
        var token = Guid.NewGuid();
        var analysis = await CreateTestAnalysisAsync(AnalysisStatus.Running, token, DateTime.UtcNow.AddMinutes(5));

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(fixture.ConnectionString)
            .Options;

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await using var ctx = new AppDbContext(options);
        var repo = new AnalysisRepository(ctx);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => repo.TryFailStartupWithoutGuardAsync(analysis.Id, token, "Cancelled", cts.Token));

        await using var verifyCtx = new AppDbContext(options);
        var row = await verifyCtx.Analyses.AsNoTracking().SingleAsync(a => a.Id == analysis.Id);
        Assert.Equal(AnalysisStatus.Running, row.Status);
        Assert.Equal(0L, await CountWorkspaceAdvisoryLocksAsync(analysis.Id));
    }

    private async Task<long> CountWorkspaceAdvisoryLocksAsync(int analysisId)
    {
        await using var checkConnection = new NpgsqlConnection(fixture.ConnectionString);
        await checkConnection.OpenAsync();
        await using var command = checkConnection.CreateCommand();
        command.CommandText = """
            SELECT count(*)
            FROM pg_locks
            WHERE locktype = 'advisory'
              AND classid = hashtext('netscope_analysis_workspace')
              AND objid = @analysisId
              AND objsubid = 2
              AND granted = true;
            """;
        command.Parameters.AddWithValue("analysisId", analysisId);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
