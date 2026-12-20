namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Результат сравнения двух завершённых анализов проекта.
/// </summary>
public class AnalysisComparisonDto
{
    /// <summary>
    /// Сведения о базовом (исходном) анализе.
    /// </summary>
    public AnalysisComparisonEndpointDto BaseAnalysis { get; set; } = null!;

    /// <summary>
    /// Сведения о целевом (сравниваемом) анализе.
    /// </summary>
    public AnalysisComparisonEndpointDto TargetAnalysis { get; set; } = null!;

    /// <summary>
    /// Сводные количественные показатели сравнения.
    /// </summary>
    public AnalysisComparisonSummaryDto Summary { get; set; } = null!;

    /// <summary>
    /// Новые замечания, появившиеся в целевом анализе.
    /// </summary>
    public IReadOnlyList<AnalysisResultDto> Added { get; set; } = [];

    /// <summary>
    /// Замечания, присутствовавшие в базовом анализе и устранённые в целевом.
    /// </summary>
    public IReadOnlyList<AnalysisResultDto> Resolved { get; set; } = [];

    /// <summary>
    /// Замечания, сохранившиеся без изменений (представлены экземплярами из целевого анализа).
    /// </summary>
    public IReadOnlyList<AnalysisResultDto> Unchanged { get; set; } = [];
}

/// <summary>
/// Краткие сведения об одном из сравниваемых анализов.
/// </summary>
public class AnalysisComparisonEndpointDto
{
    /// <summary>
    /// Идентификатор анализа.
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Идентификатор коммита, для которого выполнен анализ.
    /// </summary>
    public int CommitId { get; set; }

    /// <summary>
    /// Хэш коммита.
    /// </summary>
    public string CommitHash { get; set; } = null!;

    /// <summary>
    /// Дата и время создания коммита.
    /// </summary>
    public DateTime CommitDate { get; set; }

    /// <summary>
    /// Дата и время завершения анализа.
    /// </summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>
    /// Общее количество замечаний в анализе.
    /// </summary>
    public int FindingsCount { get; set; }
}

/// <summary>
/// Сводная статистика различий между базовым и целевым анализами.
/// </summary>
public class AnalysisComparisonSummaryDto
{
    /// <summary>
    /// Общее количество замечаний в базовом анализе.
    /// </summary>
    public int BaseTotalCount { get; set; }

    /// <summary>
    /// Общее количество замечаний в целевом анализе.
    /// </summary>
    public int TargetTotalCount { get; set; }

    /// <summary>
    /// Количество новых замечаний.
    /// </summary>
    public int AddedCount { get; set; }

    /// <summary>
    /// Количество устранённых замечаний.
    /// </summary>
    public int ResolvedCount { get; set; }

    /// <summary>
    /// Количество неизменившихся замечаний.
    /// </summary>
    public int UnchangedCount { get; set; }

    /// <summary>
    /// Чистое изменение числа замечаний (AddedCount - ResolvedCount).
    /// </summary>
    public int NetDelta { get; set; }

    /// <summary>
    /// Распределение новых замечаний по уровням важности.
    /// </summary>
    public SeverityCountsDto AddedBySeverity { get; set; } = new();

    /// <summary>
    /// Распределение устранённых замечаний по уровням важности.
    /// </summary>
    public SeverityCountsDto ResolvedBySeverity { get; set; } = new();

    /// <summary>
    /// Распределение неизменившихся замечаний по уровням важности.
    /// </summary>
    public SeverityCountsDto UnchangedBySeverity { get; set; } = new();
}

/// <summary>
/// Количество замечаний по каждому уровню важности.
/// </summary>
public class SeverityCountsDto
{
    /// <summary>
    /// Количество замечаний уровня Critical.
    /// </summary>
    public int Critical { get; set; }

    /// <summary>
    /// Количество замечаний уровня Error.
    /// </summary>
    public int Error { get; set; }

    /// <summary>
    /// Количество замечаний уровня Warning.
    /// </summary>
    public int Warning { get; set; }

    /// <summary>
    /// Количество замечаний уровня Info.
    /// </summary>
    public int Info { get; set; }
}
