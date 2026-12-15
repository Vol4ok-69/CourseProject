using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Запрос на изменение состояния, уровня критичности и параметров правила анализа в проекте.
/// </summary>
public class UpdateProjectRuleDto
{
    /// <summary>Признак включения правила в проекте.</summary>
    [Required]
    [JsonRequired]
    public required bool IsEnabled { get; set; }

    /// <summary>Переопределение уровня критичности для проекта (если не передано, сохраняется прежнее значение).</summary>
    public Severity? SeverityOverride { get; set; }

    /// <summary>При true сбрасывает проектное переопределение уровня критичности.</summary>
    public bool ResetSeverityOverride { get; set; }

    /// <summary>JSON-объект переопределений параметров правила (если не передан, сохраняется прежнее значение).</summary>
    public JsonElement? Configuration { get; set; }

    /// <summary>При true сбрасывает проектную конфигурацию правила к значениям по умолчанию.</summary>
    public bool ResetConfiguration { get; set; }
}
