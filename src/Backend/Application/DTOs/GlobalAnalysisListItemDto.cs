using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Элемент глобального пагинированного списка анализов с агрегированной сводкой замечаний.
/// </summary>
public class GlobalAnalysisListItemDto
{
    /// <summary>Идентификатор анализа.</summary>
    public int Id { get; set; }

    /// <summary>Идентификатор проекта.</summary>
    public int ProjectId { get; set; }

    /// <summary>Название проекта.</summary>
    public string ProjectName { get; set; } = string.Empty;

    /// <summary>Идентификатор коммита.</summary>
    public int CommitId { get; set; }

    /// <summary>Хэш коммита.</summary>
    public string CommitHash { get; set; } = string.Empty;

    /// <summary>Сообщение коммита (если доступно).</summary>
    public string? CommitMessage { get; set; }

    /// <summary>Дата коммита.</summary>
    public DateTime CommitDate { get; set; }

    /// <summary>Статус выполнения анализа.</summary>
    public AnalysisStatus Status { get; set; }

    /// <summary>Дата и время постановки анализа в очередь.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>Дата и время начала выполнения анализа.</summary>
    public DateTime? StartedAt { get; set; }

    /// <summary>Дата и время завершения анализа.</summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>Описание ошибки при неуспешном завершении анализа.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>Общее число замечаний анализа.</summary>
    public int FindingsCount { get; set; }

    /// <summary>Количество замечаний уровня Critical.</summary>
    public int CriticalCount { get; set; }

    /// <summary>Количество замечаний уровня Error.</summary>
    public int ErrorCount { get; set; }

    /// <summary>Количество замечаний уровня Warning.</summary>
    public int WarningCount { get; set; }

    /// <summary>Количество замечаний уровня Info.</summary>
    public int InfoCount { get; set; }
}
