using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Application.DTOs;

/// <summary>
/// Запрос на изменение состояния правила анализа в проекте.
/// </summary>
public class UpdateProjectRuleDto
{
    /// <summary>Признак включения правила в проекте.</summary>
    [Required]
    [JsonRequired]
    public required bool IsEnabled { get; set; }
}
