
using Microsoft.Extensions.Logging;
using Npgsql;
using System.Data;

namespace NetScope.Analyzers.DatabaseAnalyzer.Runner;

/// <summary>
/// Поставщик охранных блокировок на базе PostgreSQL session-level advisory locks
/// и файловых блокировок рабочего пространства (TD-003).
/// </summary>
public sealed class PostgreSqlAnalysisLeaseGuardProvider : IAnalysisLeaseGuardProvider
{
    private readonly string _connectionString;
    private readonly NetScope.Backend.Application.Interfaces.IWorkspaceFileLockProvider _workspaceFileLockProvider;
    private readonly ILogger? _logger;
    private int _acquireAttemptCount;
    private int _poolClearCount;

    internal int AcquireAttemptCount => Volatile.Read(ref _acquireAttemptCount);
    internal int PoolClearCount => Volatile.Read(ref _poolClearCount);
    internal Func<NpgsqlConnection, int, CancellationToken, Task<object?>>? LockCommandExecutorAsync { get; set; }

    public PostgreSqlAnalysisLeaseGuardProvider(
        string connectionString,
        NetScope.Backend.Application.Interfaces.IWorkspaceFileLockProvider workspaceFileLockProvider,
        ILogger? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        _connectionString = connectionString;
        _workspaceFileLockProvider = workspaceFileLockProvider
            ?? throw new ArgumentNullException(nameof(workspaceFileLockProvider));
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<IAnalysisLeaseGuard> AcquireGuardAsync(
        int analysisId,
        Guid executionToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(analysisId);

        if (executionToken == Guid.Empty)
        {
            throw new ArgumentException(
                "Не указан токен выполнения анализа.",
                nameof(executionToken));
        }

        Interlocked.Increment(ref _acquireAttemptCount);

        NpgsqlConnection? connection = null;
        FileStream? workspaceFileLock = null;

        var lockAttemptStarted = false;
        var lockAttemptCompleted = false;
        var postgresLockAcquired = false;

        try
        {
            connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);

            if (LockCommandExecutorAsync != null)
            {
                lockAttemptStarted = true;
                var customResult = await LockCommandExecutorAsync(connection, analysisId, cancellationToken);
                lockAttemptCompleted = true;
                postgresLockAcquired = customResult is true;
            }
            else
            {
                await using var lockCommand = connection.CreateCommand();
                lockCommand.CommandTimeout = 10;
                lockCommand.CommandText = """
                    SELECT pg_try_advisory_lock_shared(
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
                _logger?.LogWarning(
                    "Не удалось получить advisory lock в PostgreSQL для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}).",
                    analysisId,
                    executionToken);

                await ReleaseResourcesAsync(
                    connection,
                    workspaceFileLock,
                    analysisId,
                    lockAttemptStarted,
                    lockAttemptCompleted,
                    postgresLockAcquired);

                connection = null;
                workspaceFileLock = null;

                return CreateNotAcquiredGuard(analysisId, executionToken);
            }

            workspaceFileLock = _workspaceFileLockProvider.TryAcquireShared(analysisId);

            if (workspaceFileLock == null)
            {
                _logger?.LogWarning(
                    "Не удалось получить файловую блокировку рабочего пространства для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}).",
                    analysisId,
                    executionToken);

                await ReleaseResourcesAsync(
                    connection,
                    workspaceFileLock,
                    analysisId,
                    lockAttemptStarted,
                    lockAttemptCompleted,
                    postgresLockAcquired);

                connection = null;
                workspaceFileLock = null;

                return CreateNotAcquiredGuard(analysisId, executionToken);
            }

            var guard = new PostgreSqlAnalysisLeaseGuard(
                analysisId,
                executionToken,
                isAcquired: true,
                connection,
                workspaceFileLock,
                _logger);

            // Guard принимает владение обоими ресурсами.
            connection = null;
            workspaceFileLock = null;

            return guard;
        }
        catch (Exception ex)
        {
            _logger?.LogError(
                ex,
                "Ошибка при получении lease guard для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}).",
                analysisId,
                executionToken);

            await ReleaseResourcesAsync(
                connection,
                workspaceFileLock,
                analysisId,
                lockAttemptStarted,
                lockAttemptCompleted,
                postgresLockAcquired);

            throw;
        }
    }

    private static PostgreSqlAnalysisLeaseGuard CreateNotAcquiredGuard(
        int analysisId,
        Guid executionToken)
    {
        return new PostgreSqlAnalysisLeaseGuard(
            analysisId,
            executionToken,
            isAcquired: false,
            connection: null,
            workspaceFileLock: null);
    }

    private async Task ReleaseResourcesAsync(
        NpgsqlConnection? connection,
        FileStream? workspaceFileLock,
        int analysisId,
        bool lockAttemptStarted,
        bool lockAttemptCompleted,
        bool postgresLockAcquired)
    {
        // Сначала освобождаем файловый дескриптор.
        if (workspaceFileLock != null)
        {
            try
            {
                await workspaceFileLock.DisposeAsync();
            }
            catch
            {
                try
                {
                    workspaceFileLock.Dispose();
                }
                catch
                {
                    // Продолжаем освобождение PostgreSQL-соединения.
                }
            }
        }

        if (connection == null)
        {
            return;
        }

        try
        {
            // Если запрос был отправлен, но результат не получен,
            // состояние session-level lock неизвестно.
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
                            SELECT pg_advisory_unlock_shared(
                                hashtext('netscope_analysis_workspace'),
                                @analysisId);
                            """;

                        unlockCommand.Parameters.AddWithValue("analysisId", analysisId);

                        // Завершившийся запрос подтверждает, что сервер обработал unlock.
                        // false означает, что блокировка уже отсутствовала.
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
                    // Соединение с неизвестным состоянием блокировки не должно
                    // возвращаться в пул для повторного использования.
                    Interlocked.Increment(ref _poolClearCount);
                    NpgsqlConnection.ClearPool(connection);
                }
                catch
                {
                    // Не прерываем обязательное закрытие соединения.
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
                // Не скрываем исходное исключение ошибкой освобождения соединения.
            }
        }
    }
}
