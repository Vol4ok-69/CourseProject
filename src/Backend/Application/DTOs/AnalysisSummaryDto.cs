using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Краткие сведения об анализе проекта в истории анализов (без детальных замечаний проверок).
/// </summary>
public class AnalysisSummaryDto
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
    /// Хэш коммита в Git.
    /// </summary>
    public string CommitHash { get; set; } = null!;

    /// <summary>
    /// Дата и время создания коммита.
    /// </summary>
    public DateTime CommitDate { get; set; }

    /// <summary>
    /// Текущий статус выполнения анализа.
    /// </summary>
    public AnalysisStatus Status { get; set; }

    /// <summary>
    /// Дата и время создания задачи анализа в очереди.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Дата и время фактического начала выполнения анализа.
    /// </summary>
    public DateTime? StartedAt { get; set; }

    /// <summary>
    /// Дата и время завершения анализа.
    /// </summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>
    /// Сообщение об ошибке при сбое выполнения анализа. Равно null при успешном завершении.
    /// </summary>
    public string? ErrorMessage { get; set; }
}
