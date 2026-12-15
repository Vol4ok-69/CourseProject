using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Представляет глобальное правило анализа без привязки к проекту.
/// </summary>
public class AnalysisRuleDto
{
    /// <summary>Уникальный идентификатор правила.</summary>
    public int Id { get; set; }

    /// <summary>Уникальный код правила.</summary>
    public string Code { get; set; } = null!;

    /// <summary>Название правила.</summary>
    public string Name { get; set; } = null!;

    /// <summary>Описание правила.</summary>
    public string? Description { get; set; }

    /// <summary>Тип анализатора, к которому относится правило.</summary>
    public AnalyzerType AnalyzerType { get; set; }

    /// <summary>Уровень критичности по умолчанию.</summary>
    public Severity DefaultSeverity { get; set; }

    /// <summary>Глобальный признак активности правила.</summary>
    public bool IsActive { get; set; }
}
