using Application.DTOs;
using Application.Interfaces.Repositories;
using Domain.Entities;

namespace Application.Services;

/// <summary>
/// Сервис управления настройками правил анализа на уровне проекта.
/// </summary>
public class ProjectRuleService(IProjectRuleRepository projectRuleRepository)
{
    /// <summary>
    /// Возвращает полный каталог правил анализа с текущим состоянием включения для указанного проекта.
    /// </summary>
    public async Task<IReadOnlyList<ProjectRuleDto>> GetProjectRulesAsync(int projectId, CancellationToken cancellationToken = default)
    {
        var rules = await projectRuleRepository.GetAllRulesAsync(cancellationToken);
        var settings = await projectRuleRepository.GetSettingsByProjectIdAsync(projectId, cancellationToken);

        var settingsMap = settings.ToDictionary(s => s.RuleId, s => s.IsEnabled);

        return [.. rules.Select(rule => new ProjectRuleDto
        {
            Id = rule.Id,
            Code = rule.Code,
            Name = rule.Name,
            Description = rule.Description,
            AnalyzerType = rule.AnalyzerType,
            DefaultSeverity = rule.DefaultSeverity,
            IsActive = rule.IsActive,
            IsEnabled = !settingsMap.TryGetValue(rule.Id, out var isEnabled) || isEnabled
        })];
    }

    /// <summary>
    /// Возвращает отдельное правило анализа по его идентификатору для конкретного проекта.
    /// </summary>
    public async Task<ProjectRuleDto?> GetProjectRuleByIdAsync(int projectId, int ruleId, CancellationToken cancellationToken = default)
    {
        var rule = await projectRuleRepository.GetRuleByIdAsync(ruleId, cancellationToken);
        if (rule is null)
        {
            return null;
        }

        var setting = await projectRuleRepository.GetSettingAsync(projectId, ruleId, cancellationToken);

        return new ProjectRuleDto
        {
            Id = rule.Id,
            Code = rule.Code,
            Name = rule.Name,
            Description = rule.Description,
            AnalyzerType = rule.AnalyzerType,
            DefaultSeverity = rule.DefaultSeverity,
            IsActive = rule.IsActive,
            IsEnabled = setting?.IsEnabled ?? true
        };
    }

    /// <summary>
    /// Возвращает глобальное правило анализа по его идентификатору.
    /// </summary>
    public async Task<AnalysisRuleDto?> GetAnalysisRuleByIdAsync(int ruleId, CancellationToken cancellationToken = default)
    {
        var rule = await projectRuleRepository.GetRuleByIdAsync(ruleId, cancellationToken);
        if (rule is null)
        {
            return null;
        }

        return new AnalysisRuleDto
        {
            Id = rule.Id,
            Code = rule.Code,
            Name = rule.Name,
            Description = rule.Description,
            AnalyzerType = rule.AnalyzerType,
            DefaultSeverity = rule.DefaultSeverity,
            IsActive = rule.IsActive
        };
    }

    /// <summary>
    /// Обновляет состояние включения правила для проекта или создаёт настройку, если она отсутствует.
    /// </summary>
    public async Task<ProjectRuleDto?> UpdateProjectRuleAsync(
        int projectId,
        int ruleId,
        bool isEnabled,
        CancellationToken cancellationToken = default)
    {
        var rule = await projectRuleRepository.GetRuleByIdAsync(ruleId, cancellationToken);
        if (rule is null)
        {
            return null;
        }

        var existingSetting = await projectRuleRepository.GetSettingAsync(projectId, ruleId, cancellationToken);
        if (existingSetting is null)
        {
            var newSetting = new ProjectRuleSetting
            {
                ProjectId = projectId,
                RuleId = ruleId,
                IsEnabled = isEnabled
            };

            await projectRuleRepository.AddSettingAsync(newSetting, cancellationToken);
        }
        else
        {
            existingSetting.IsEnabled = isEnabled;
            await projectRuleRepository.UpdateSettingAsync(existingSetting, cancellationToken);
        }

        return new ProjectRuleDto
        {
            Id = rule.Id,
            Code = rule.Code,
            Name = rule.Name,
            Description = rule.Description,
            AnalyzerType = rule.AnalyzerType,
            DefaultSeverity = rule.DefaultSeverity,
            IsActive = rule.IsActive,
            IsEnabled = isEnabled
        };
    }
}
