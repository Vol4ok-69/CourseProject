using System.Text.Json;
using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Domain.Entities;

namespace NetScope.Backend.Application.Services;

/// <summary>
/// Результат обновления настроек правила проекта.
/// </summary>
public sealed class ProjectRuleUpdateResult
{
    /// <summary>Признак того, что проект или правило не найдены.</summary>
    public bool IsNotFound { get; init; }

    /// <summary>Признак ошибки валидации входных параметров.</summary>
    public bool IsValidationFailed { get; init; }

    /// <summary>Обновлённое DTO правила проекта при успешном сохранении.</summary>
    public ProjectRuleDto? Rule { get; init; }

    /// <summary>Словарь ошибок валидации по полям.</summary>
    public IReadOnlyDictionary<string, string[]> ValidationErrors { get; init; } =
        new Dictionary<string, string[]>();

    /// <summary>Создаёт результат для отсутствующего проекта или правила.</summary>
    public static ProjectRuleUpdateResult NotFound() => new() { IsNotFound = true };

    /// <summary>Создаёт результат с ошибками валидации.</summary>
    /// <param name="errors">Словарь ошибок по ключам параметров.</param>
    public static ProjectRuleUpdateResult ValidationFailure(IReadOnlyDictionary<string, string[]> errors) =>
        new() { IsValidationFailed = true, ValidationErrors = errors };

    /// <summary>Создаёт успешный результат обновления правила.</summary>
    /// <param name="rule">Обновлённые настройки правила.</param>
    public static ProjectRuleUpdateResult Success(ProjectRuleDto rule) => new() { Rule = rule };
}

/// <summary>
/// Сервис управления настройками правил анализа на уровне проекта.
/// </summary>
public class ProjectRuleService(IProjectRuleRepository projectRuleRepository)
{
    /// <summary>
    /// Возвращает полный каталог правил анализа с текущими настройками для указанного проекта.
    /// </summary>
    public async Task<IReadOnlyList<ProjectRuleDto>> GetProjectRulesAsync(int projectId, CancellationToken cancellationToken = default)
    {
        var rules = await projectRuleRepository.GetAllRulesAsync(cancellationToken);
        var settings = await projectRuleRepository.GetSettingsByProjectIdAsync(projectId, cancellationToken);

        var settingsMap = settings.ToDictionary(s => s.RuleId);

        return [.. rules.Select(rule =>
        {
            settingsMap.TryGetValue(rule.Id, out var setting);
            return MapToProjectRuleDto(rule, setting);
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
        return MapToProjectRuleDto(rule, setting);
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
    /// Обновляет только состояние включения правила для проекта (обратная совместимость).
    /// Ранее сохранённые <c>SeverityOverride</c> и <c>Configuration</c> сохраняются.
    /// </summary>
    public async Task<ProjectRuleDto?> UpdateProjectRuleAsync(
        int projectId,
        int ruleId,
        bool isEnabled,
        CancellationToken cancellationToken = default)
    {
        var result = await UpdateProjectRuleAsync(
            projectId,
            ruleId,
            new UpdateProjectRuleDto { IsEnabled = isEnabled },
            cancellationToken);

        return result.IsNotFound ? null : result.Rule;
    }

    /// <summary>
    /// Обновляет состояние включения, переопределение критичности и конфигурацию правила для проекта.
    /// </summary>
    public async Task<ProjectRuleUpdateResult> UpdateProjectRuleAsync(
        int projectId,
        int ruleId,
        UpdateProjectRuleDto dto,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        var rule = await projectRuleRepository.GetRuleByIdAsync(ruleId, cancellationToken);
        if (rule is null)
        {
            return ProjectRuleUpdateResult.NotFound();
        }

        string? validatedConfigJson = null;
        var shouldUpdateConfig = false;

        if (dto.ResetConfiguration)
        {
            shouldUpdateConfig = true;
            validatedConfigJson = null;
        }
        else if (dto.Configuration.HasValue && dto.Configuration.Value.ValueKind != JsonValueKind.Null)
        {
            var validation = RuleConfigurationCatalog.ValidateAndNormalize(rule.Code, dto.Configuration.Value);
            if (!validation.IsValid)
            {
                return ProjectRuleUpdateResult.ValidationFailure(validation.Errors);
            }

            shouldUpdateConfig = true;
            validatedConfigJson = validation.CanonicalJson;
        }

        var existingSetting = await projectRuleRepository.GetSettingAsync(projectId, ruleId, cancellationToken);
        ProjectRuleSetting targetSetting;

        if (existingSetting is null)
        {
            targetSetting = new ProjectRuleSetting
            {
                ProjectId = projectId,
                RuleId = ruleId,
                IsEnabled = dto.IsEnabled,
                SeverityOverride = dto.ResetSeverityOverride ? null : dto.SeverityOverride,
                Configuration = shouldUpdateConfig ? validatedConfigJson : null
            };

            await projectRuleRepository.AddSettingAsync(targetSetting, cancellationToken);
        }
        else
        {
            existingSetting.IsEnabled = dto.IsEnabled;

            if (dto.ResetSeverityOverride)
            {
                existingSetting.SeverityOverride = null;
            }
            else if (dto.SeverityOverride.HasValue)
            {
                existingSetting.SeverityOverride = dto.SeverityOverride.Value;
            }

            if (shouldUpdateConfig)
            {
                existingSetting.Configuration = validatedConfigJson;
            }

            await projectRuleRepository.UpdateSettingAsync(existingSetting, cancellationToken);
            targetSetting = existingSetting;
        }

        return ProjectRuleUpdateResult.Success(MapToProjectRuleDto(rule, targetSetting));
    }

    private static ProjectRuleDto MapToProjectRuleDto(AnalysisRule rule, ProjectRuleSetting? setting)
    {
        var severityOverride = setting?.SeverityOverride;
        var savedConfigurationJson = setting?.Configuration;
        var defaultConfig = RuleConfigurationCatalog.GetDefaultConfiguration(rule.Code);
        var effectiveConfig = RuleConfigurationCatalog.GetEffectiveConfiguration(rule.Code, savedConfigurationJson);

        JsonElement? parsedSavedConfig = null;
        if (!string.IsNullOrWhiteSpace(savedConfigurationJson))
        {
            try
            {
                parsedSavedConfig = RuleConfigurationCatalog.ParseConfiguration(savedConfigurationJson);
            }
            catch (JsonException)
            {
                parsedSavedConfig = null;
            }
        }

        return new ProjectRuleDto
        {
            Id = rule.Id,
            Code = rule.Code,
            Name = rule.Name,
            Description = rule.Description,
            AnalyzerType = rule.AnalyzerType,
            DefaultSeverity = rule.DefaultSeverity,
            SeverityOverride = severityOverride,
            EffectiveSeverity = severityOverride ?? rule.DefaultSeverity,
            Configuration = parsedSavedConfig,
            DefaultConfiguration = defaultConfig,
            EffectiveConfiguration = effectiveConfig,
            IsActive = rule.IsActive,
            IsEnabled = setting?.IsEnabled ?? true
        };
    }
}
