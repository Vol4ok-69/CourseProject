using System.Data;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace NetScope.Analyzers.DatabaseAnalyzer.Runner;

/// <summary>
/// Реализация lease guard на базе shared session-level advisory lock PostgreSQL (TD-003).
/// Владеет выделенным физическим соединением NpgsqlConnection, удерживающим блокировку,
/// и файловым дескриптором совместной блокировки на протяжении защищённых операций с рабочим каталогом анализа.
/// </summary>
public sealed class PostgreSqlAnalysisLeaseGuard : IAnalysisLeaseGuard
{
    private readonly NpgsqlConnection? _connection;
    private readonly FileStream? _workspaceFileLock;
    private readonly ILogger? _logger;
    private readonly int? _connectionProcessId;
    private readonly SemaphoreSlim _connectionLock = new(1, 1);
    private int _disposed;

    public PostgreSqlAnalysisLeaseGuard(
        int analysisId,
        Guid executionToken,
        bool isAcquired,
        NpgsqlConnection? connection,
        FileStream? workspaceFileLock,
        ILogger? logger = null)
    {
        AnalysisId = analysisId;
        ExecutionToken = executionToken;
        IsAcquired = isAcquired;
        _connection = connection;
        _workspaceFileLock = workspaceFileLock;
        _logger = logger;

        try
        {
            _connectionProcessId = connection?.ProcessID;
        }
        catch
        {
            _connectionProcessId = null;
        }
    }

    /// <inheritdoc />
    public int AnalysisId { get; }

    /// <inheritdoc />
    public Guid ExecutionToken { get; }

    /// <inheritdoc />
    public bool IsAcquired { get; }

    /// <inheritdoc />
    public bool RequiresSessionAdvisoryLock => true;

    /// <summary>
    /// Физическое соединение NpgsqlConnection, удерживающее shared session-level advisory lock.
    /// </summary>
    public System.Data.Common.DbConnection? Connection =>
        _disposed == 0 && _connection?.State == ConnectionState.Open ? _connection : null;

    /// <summary>
    /// Идентификатор серверного процесса PostgreSQL (backend PID) удерживаемого соединения.
    /// </summary>
    public int? ConnectionProcessId
    {
        get
        {
            if (_disposed != 0 || _connection == null)
            {
                return null;
            }

            return _connectionProcessId > 0 ? _connectionProcessId : null;
        }
    }

    /// <inheritdoc />
    public Task<bool> ValidateOwnershipAsync(CancellationToken cancellationToken = default)
        => ValidateOwnershipAsync([1, 2, 3], cancellationToken);

    /// <inheritdoc />
    public async Task<bool> ValidateOwnershipAsync(int[] allowedStatuses, CancellationToken cancellationToken = default)
    {
        if (_disposed != 0 || !IsAcquired || _connection == null)
        {
            _logger?.LogWarning(
                "ValidateOwnershipAsync вернул false для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}): Disposed={IsDisposed}, IsAcquired={IsAcquired}, HasConnection={HasConnection}.",
                AnalysisId,
                ExecutionToken,
                _disposed != 0,
                IsAcquired,
                _connection != null);
            return false;
        }

        if (_workspaceFileLock == null ||
            !_workspaceFileLock.CanRead ||
            _workspaceFileLock.SafeFileHandle.IsClosed ||
            _workspaceFileLock.SafeFileHandle.IsInvalid)
        {
            _logger?.LogWarning(
                "ValidateOwnershipAsync вернул false для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}): некорректный файловый замок (HasLock={HasLock}, CanRead={CanRead}, IsClosed={IsClosed}, IsInvalid={IsInvalid}).",
                AnalysisId,
                ExecutionToken,
                _workspaceFileLock != null,
                _workspaceFileLock?.CanRead ?? false,
                _workspaceFileLock?.SafeFileHandle.IsClosed ?? false,
                _workspaceFileLock?.SafeFileHandle.IsInvalid ?? false);
            return false;
        }

        if (allowedStatuses == null || allowedStatuses.Length == 0)
        {
            allowedStatuses = [1, 2, 3];
        }

        var lockAcquired = false;
        try
        {
            await _connectionLock.WaitAsync(cancellationToken);
            lockAcquired = true;

            if (_disposed != 0 || !IsAcquired || _connection == null)
            {
                _logger?.LogWarning(
                    "ValidateOwnershipAsync вернул false для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}): Disposed={IsDisposed}, IsAcquired={IsAcquired}, HasConnection={HasConnection}.",
                    AnalysisId,
                    ExecutionToken,
                    _disposed != 0,
                    IsAcquired,
                    _connection != null);
                return false;
            }

            if (_workspaceFileLock == null ||
                !_workspaceFileLock.CanRead ||
                _workspaceFileLock.SafeFileHandle.IsClosed ||
                _workspaceFileLock.SafeFileHandle.IsInvalid)
            {
                _logger?.LogWarning(
                    "ValidateOwnershipAsync вернул false для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}): некорректный файловый замок (HasLock={HasLock}, CanRead={CanRead}, IsClosed={IsClosed}, IsInvalid={IsInvalid}).",
                    AnalysisId,
                    ExecutionToken,
                    _workspaceFileLock != null,
                    _workspaceFileLock?.CanRead ?? false,
                    _workspaceFileLock?.SafeFileHandle.IsClosed ?? false,
                    _workspaceFileLock?.SafeFileHandle.IsInvalid ?? false);
                return false;
            }

            if (_connection.State != ConnectionState.Open)
            {
                _logger?.LogWarning(
                    "ValidateOwnershipAsync вернул false для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}): соединение PostgreSQL не открыто (State={ConnectionState}, PID={ConnectionProcessId}).",
                    AnalysisId,
                    ExecutionToken,
                    _connection.State,
                    ConnectionProcessId);
                return false;
            }

            await using var cmd = _connection.CreateCommand();
            cmd.CommandText = """
                SELECT CASE
                    WHEN EXISTS (
                        SELECT 1 FROM pg_locks
                        WHERE locktype = 'advisory'
                          AND classid = hashtext('netscope_analysis_workspace')
                          AND objid = @analysisId
                          AND objsubid = 2
                          AND pid = pg_backend_pid()
                          AND mode = 'ShareLock'
                          AND granted = true
                    ) AND EXISTS (
                        SELECT 1 FROM "Analyses"
                        WHERE "Id" = @analysisId
                          AND "ExecutionToken" = @executionToken
                          AND "AnalysisStatusId" = ANY(@allowedStatuses)
                    ) THEN 1
                    ELSE 0
                END;
                """;

            cmd.Parameters.AddWithValue("analysisId", AnalysisId);
            cmd.Parameters.AddWithValue("executionToken", ExecutionToken);
            cmd.Parameters.AddWithValue("allowedStatuses", allowedStatuses);

            var result = await cmd.ExecuteScalarAsync(cancellationToken);
            var isValid = result is 1 or 1L;
            if (!isValid)
            {
                _logger?.LogWarning(
                    "ValidateOwnershipAsync вернул false для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}): SQL-проверка advisory lock / статуса вернула {SqlResult} (AllowedStatuses={AllowedStatuses}, PID={ConnectionProcessId}).",
                    AnalysisId,
                    ExecutionToken,
                    result,
                    allowedStatuses,
                    ConnectionProcessId);
            }

            return isValid;
        }
        catch (OperationCanceledException ex)
        {
            _logger?.LogWarning(
                ex,
                "ValidateOwnershipAsync вернул false для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}): операция отменена (PID={ConnectionProcessId}).",
                AnalysisId,
                ExecutionToken,
                ConnectionProcessId);
            return false;
        }
        catch (Exception ex)
        {
            // При сбое сети, обрыве сокета или потере соединения подтверждение владения возвращает false
            _logger?.LogWarning(
                ex,
                "ValidateOwnershipAsync вернул false для анализа {AnalysisId} (ExecutionToken: {ExecutionToken}) из-за исключения при SQL-проверке (PID={ConnectionProcessId}).",
                AnalysisId,
                ExecutionToken,
                ConnectionProcessId);
            return false;
        }
        finally
        {
            if (lockAcquired)
            {
                _connectionLock.Release();
            }
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        var lockAcquired = false;
        try
        {
            lockAcquired = await _connectionLock.WaitAsync(TimeSpan.FromSeconds(5));

            if (_connection != null)
            {
                try
                {
                    if (IsAcquired && _connection.State == ConnectionState.Open)
                    {
                        await using var unlockCmd = _connection.CreateCommand();
                        unlockCmd.CommandTimeout = 10;
                        unlockCmd.CommandText = "SELECT pg_advisory_unlock_shared(hashtext('netscope_analysis_workspace'), @analysisId);";
                        unlockCmd.Parameters.AddWithValue("analysisId", AnalysisId);
                        await unlockCmd.ExecuteScalarAsync(CancellationToken.None);
                    }
                }
                catch
                {
                    // При ошибке снятия блокировки принудительно очищаем пул для этого соединения,
                    // чтобы исключить передачу загрязнённого физического соединения другим клиентам.
                    try
                    {
                        NpgsqlConnection.ClearPool(_connection);
                    }
                    catch
                    {
                    }
                }
                finally
                {
                    // Закрываем физическое соединение и возвращаем в пул
                    await _connection.DisposeAsync();
                }
            }
        }
        finally
        {
            if (lockAcquired)
            {
                _connectionLock.Release();
            }

            if (_workspaceFileLock != null)
            {
                try
                {
                    await _workspaceFileLock.DisposeAsync();
                }
                catch
                {
                    _workspaceFileLock.Dispose();
                }
            }
        }
    }
}
