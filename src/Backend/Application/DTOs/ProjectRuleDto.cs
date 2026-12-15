using System.Text.Json;
using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Представляет правило анализа вместе с его текущей настройкой для проекта.
/// </summary>
public class ProjectRuleDto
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

    /// <summary>Проектное переопределение уровня критичности (если задано).</summary>
    public Severity? SeverityOverride { get; set; }

    /// <summary>Итоговый уровень критичности правила в проекте (SeverityOverride ?? DefaultSeverity).</summary>
    public Severity EffectiveSeverity { get; set; }

    /// <summary>Сохранённые переопределения параметров правила для проекта или null.</summary>
    public JsonElement? Configuration { get; set; }

    /// <summary>Параметры правила по умолчанию из каталога или null, если правило не настраивается.</summary>
    public JsonElement? DefaultConfiguration { get; set; }

    /// <summary>Итоговые параметры правила (слияние DefaultConfiguration и Configuration) или null.</summary>
    public JsonElement? EffectiveConfiguration { get; set; }

    /// <summary>Глобальный признак активности правила.</summary>
    public bool IsActive { get; set; }

    /// <summary>Признак включения правила в настройках проекта.</summary>
    public bool IsEnabled { get; set; }
}
