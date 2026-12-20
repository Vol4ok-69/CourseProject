using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Application.Interfaces.Repositories;

/// <summary>
/// Репозиторий для управления задачами анализа и их результатами.
/// </summary>
public interface IAnalysisRepository
{
    /// <summary>Возвращает задачу анализа по её идентификатору.</summary>
    /// <param name="id">Идентификатор анализа.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Найденный анализ или <c>null</c>.</returns>
    Task<Analysis?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает идентификатор проекта для указанного анализа без загрузки коллекции Results.
    /// </summary>
    Task<int?> GetProjectIdByAnalysisIdAsync(int analysisId, CancellationToken cancellationToken = default);

    /// <summary>Возвращает постраничный список анализов для указанного коммита.</summary>
    /// <param name="commitId">Идентификатор коммита.</param>
    /// <param name="page">Номер страницы.</param>
    /// <param name="pageSize">Размер страницы.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Кортеж из списка анализов текущей страницы и их общего количества.</returns>
    Task<(IReadOnlyList<Analysis> Items, int TotalCount)> GetByCommitIdAsync(int commitId, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает постраничный список анализов всех коммитов указанного проекта (без загрузки Results).
    /// </summary>
    Task<(IReadOnlyList<Analysis> Items, int TotalCount)> GetByProjectIdAsync(int projectId, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает глобальный пагинированный список анализов с агрегатами замечаний по уровням критичности.
    /// </summary>
    Task<(IReadOnlyList<GlobalAnalysisListItemDto> Items, int TotalCount)> GetGlobalPagedAsync(
        int? ownerId,
        int? projectId,
        AnalysisStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
        => Task.FromResult<(IReadOnlyList<GlobalAnalysisListItemDto> Items, int TotalCount)>(([], 0));

    /// <summary>
    /// Возвращает последний созданный анализ проекта (с загрузкой Results, Commit и Project).
    /// </summary>
    Task<Analysis?> GetLatestByProjectIdAsync(int projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает анализ по идентификатору с проверкой принадлежности к проекту (с загрузкой Results, Commit и Project).
    /// </summary>
    Task<Analysis?> GetByIdForProjectAsync(int analysisId, int projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает предыдущий завершённый (Completed) анализ проекта относительно указанного момента создания и идентификатора.
    /// </summary>
    Task<Analysis?> GetPreviousCompletedForProjectAsync(
        int projectId,
        DateTime beforeCreatedAt,
        int beforeId,
        CancellationToken cancellationToken = default)
        => Task.FromResult<Analysis?>(null);

    /// <summary>
    /// Возвращает последний завершённый (Completed) анализ указанного коммита.
    /// </summary>
    Task<Analysis?> GetLatestCompletedByCommitIdAsync(
        int commitId,
        CancellationToken cancellationToken = default)
        => Task.FromResult<Analysis?>(null);

    /// <summary>
    /// Возвращает отдельный результат анализа по идентификатору с загрузкой AnalysisRule, Analysis, Commit и Project.
    /// </summary>
    Task<AnalysisResult?> GetResultByIdAsync(int resultId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Выполняет серверную фильтрацию, сортировку и пагинацию результатов анализа в БД.
    /// </summary>
    Task<(IReadOnlyList<AnalysisResult> Items, int TotalCount)> QueryResultsAsync(
        int analysisId,
        IReadOnlyCollection<Severity>? severities,
        string sortBy,
        bool sortDescending,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    /// <summary>Добавляет новую задачу анализа в репозиторий.</summary>
    /// <param name="analysis">Сущность анализа.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task AddAsync(Analysis analysis, CancellationToken cancellationToken = default);

    /// <summary>Сохраняет изменения существующей задачи анализа.</summary>
    /// <param name="analysis">Сущность анализа.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    Task UpdateAsync(Analysis analysis, CancellationToken cancellationToken = default);

    /// <summary>
    /// Проверяет, существует ли активная задача анализа (со статусом Pending или Running) для указанного коммита.
    /// </summary>
    Task<bool> HasActiveAnalysisAsync(int commitId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Открывает транзакционную область блокировки для конкурентобезопасной постановки анализа в очередь.
    /// В PostgreSQL использует advisory lock по идентификатору коммита.
    /// </summary>
    Task<IAnalysisRepositoryTransaction> BeginEnqueueTransactionAsync(int commitId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Атомарно захватывает следующую ожидающую (Pending) или зависшую (Running с истекшей арендой) задачу.
    /// Переводит её в статус Running, фиксирует StartedAt, новый срок аренды и уникальный ExecutionToken.
    /// </summary>
    Task<Analysis?> TryAcquireNextPendingOrStaleAsync(
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Продлевает срок аренды выполняющейся задачи при условии совпадения ExecutionToken.
    /// </summary>
    Task<bool> RenewLeaseAsync(
        int analysisId,
        Guid executionToken,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Атомарно фиксирует успешное завершение анализа с сохранением результатов,
    /// только если текущий статус Running, совпадает ExecutionToken, аренда не истекла
    /// и удерживается соответствующий advisory lock guard.
    /// В PostgreSQL запись выполняется непосредственно через физическое соединение guard,
    /// удерживающее блокировку сессии, что гарантирует отсутствие TOCTOU.
    /// </summary>
    Task<bool> CompleteAsync(
        int analysisId,
        Guid executionToken,
        IReadOnlyList<AnalysisResult> results,
        IAnalysisLeaseGuard guard,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Атомарно переводит анализ в статус Failed с сохранением причины ошибки,
    /// только если текущий статус Running, совпадает ExecutionToken, аренда не истекла
    /// и удерживается соответствующий advisory lock guard.
    /// В PostgreSQL запись выполняется непосредственно через физическое соединение guard,
    /// удерживающее блокировку сессии, что гарантирует отсутствие TOCTOU.
    /// </summary>
    Task<bool> FailAsync(
        int analysisId,
        Guid executionToken,
        string? errorMessage,
        IAnalysisLeaseGuard guard,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Атомарно переводит незапущенную задачу анализа из статуса Running в статус Failed,
    /// если не удалось получить охранную блокировку до старта выполнения.
    /// Операция защищена проверкой совпадения ExecutionToken, статуса Running
    /// и отсутствия активной shared advisory-блокировки другого исполнителя.
    /// </summary>
    Task<bool> TryFailStartupWithoutGuardAsync(
        int analysisId,
        Guid executionToken,
        string errorMessage,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Атомарно планирует повторную попытку выполнения анализа (перевод в Pending с отложенным NextAttemptAt),
    /// сбрасывая ExecutionToken и LeaseExpiration, только если текущий статус Running,
    /// совпадает ExecutionToken, аренда не истекла и удерживается соответствующий advisory lock guard.
    /// В PostgreSQL запись выполняется непосредственно через физическое соединение guard,
    /// удерживающее блокировку сессии, что гарантирует отсутствие TOCTOU.
    /// </summary>
    Task<bool> ScheduleRetryAsync(
        int analysisId,
        Guid executionToken,
        DateTime nextAttemptAt,
        string errorMessage,
        IAnalysisLeaseGuard guard,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает идентификатор серверного процесса PostgreSQL (backend PID) базового соединения репозитория, если применимо.
    /// </summary>
    int? GetConnectionProcessId() => null;

    /// <summary>Возвращает полный каталог правил анализа.</summary>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список всех правил анализа.</returns>
    Task<IReadOnlyList<AnalysisRule>> GetAllRulesAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<AnalysisRule>>([]);

    /// <summary>Возвращает настройки правил анализа для указанного проекта.</summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список настроек правил проекта.</returns>
    Task<IReadOnlyList<ProjectRuleSetting>> GetProjectRuleSettingsAsync(int projectId, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ProjectRuleSetting>>([]);

    /// <summary>
    /// Возвращает состояние задачи анализа вместе с backend PID соединения PostgreSQL,
    /// на котором был выполнен запрос, если используется провайдер Npgsql.
    /// </summary>
    /// <remarks>
    /// Для Npgsql значение ProcessId считывается из того же физического соединения,
    /// через которое загружается Analysis и связанные Results.
    /// Для других провайдеров ProcessId может быть null.
    /// Возвращаемое значение ProcessId предназначено для диагностики и проверки
    /// идентичности PostgreSQL backend, а не является самостоятельным подтверждением
    /// владения задачей.
    /// </remarks>
    /// <param name="id">Идентификатор анализа.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Состояние анализа и backend PID, если он доступен.</returns>
    Task<(Analysis? Analysis, int? ProcessId)> GetAnalysisWithProcessIdAsync(
        int id,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Атомарно удаляет анализ в терминальном статусе (Completed или Failed),
    /// если для него не удерживается активный PostgreSQL advisory lock.
    /// </summary>
    Task<Application.Services.AnalysisDeleteOutcome> DeleteTerminalAsync(
        int analysisId,
        int? projectId = null,
        CancellationToken cancellationToken = default)
        => Task.FromResult(Application.Services.AnalysisDeleteOutcome.Deleted);

    /// <summary>
    /// Атомарно удаляет все ошибочные анализы (Failed) указанного проекта без активного advisory lock.
    /// </summary>
    Task<int> DeleteFailedByProjectAsync(
        int projectId,
        CancellationToken cancellationToken = default)
        => Task.FromResult(0);
}
