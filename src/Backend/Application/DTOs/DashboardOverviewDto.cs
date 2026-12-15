using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Агрегированные показатели сводной панели (dashboard).
/// Счётчики замечаний рассчитываются строго по последнему анализу каждого доступного проекта.
/// </summary>
public class DashboardSummaryDto
{
    /// <summary>Количество доступных проектов.</summary>
    public int ProjectsCount { get; set; }

    /// <summary>Общее количество анализов по доступным проектам.</summary>
    public int AnalysesCount { get; set; }

    /// <summary>Количество активных анализов (в статусах Pending или Running).</summary>
    public int ActiveAnalysesCount { get; set; }

    /// <summary>Суммарное количество замечаний в последних анализах доступных проектов.</summary>
    public int TotalFindingsCount { get; set; }

    /// <summary>Количество замечаний уровня Critical в последних анализах.</summary>
    public int CriticalCount { get; set; }

    /// <summary>Количество замечаний уровня Error в последних анализах.</summary>
    public int ErrorCount { get; set; }

    /// <summary>Количество замечаний уровня Warning в последних анализах.</summary>
    public int WarningCount { get; set; }

    /// <summary>Количество замечаний уровня Info в последних анализах.</summary>
    public int InfoCount { get; set; }
}

/// <summary>
/// Краткая карточка проекта для сводной панели (dashboard).
/// </summary>
public class DashboardProjectItemDto
{
    /// <summary>Идентификатор проекта.</summary>
    public int Id { get; set; }

    /// <summary>Название проекта.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>URL репозитория GitHub.</summary>
    public string RepoUrl { get; set; } = string.Empty;

    /// <summary>Идентификатор владельца проекта.</summary>
    public int OwnerId { get; set; }

    /// <summary>Общее количество анализов проекта.</summary>
    public int AnalysesCount { get; set; }

    /// <summary>Идентификатор последнего анализа проекта (если есть).</summary>
    public int? LatestAnalysisId { get; set; }

    /// <summary>Статус последнего анализа проекта (если есть).</summary>
    public AnalysisStatus? LatestAnalysisStatus { get; set; }

    /// <summary>Дата последнего анализа проекта (если есть).</summary>
    public DateTime? LatestAnalysisAt { get; set; }

    /// <summary>Количество замечаний в последнем анализе проекта.</summary>
    public int LatestFindingsCount { get; set; }

    /// <summary>Количество замечаний уровня Critical в последнем анализе проекта.</summary>
    public int LatestCriticalCount { get; set; }

    /// <summary>Количество отключённых правил анализа для проекта.</summary>
    public int DisabledRulesCount { get; set; }

    /// <summary>Последняя синхронизированная ветка GitHub (если выполнялась синхронизация).</summary>
    public string? LastSyncedBranch { get; set; }

    /// <summary>Дата и время последней синхронизации GitHub.</summary>
    public DateTime? LastSyncedAt { get; set; }
}

/// <summary>
/// Сводные данные для главной страницы Desktop-клиента.
/// </summary>
public class DashboardOverviewDto
{
    /// <summary>Общие агрегированные счётчики.</summary>
    public DashboardSummaryDto Summary { get; set; } = new();

    /// <summary>Недавно активные проекты (до 6 записей).</summary>
    public IReadOnlyList<DashboardProjectItemDto> RecentProjects { get; set; } = [];

    /// <summary>Последние анализы (до 10 записей).</summary>
    public IReadOnlyList<GlobalAnalysisListItemDto> RecentAnalyses { get; set; } = [];
}
