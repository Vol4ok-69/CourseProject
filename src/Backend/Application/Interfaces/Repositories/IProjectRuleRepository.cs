using NetScope.Backend.Domain.Entities;

namespace NetScope.Backend.Application.Interfaces.Repositories;

/// <summary>
/// Репозиторий для работы с каталогом правил анализа и настройками правил проекта.
/// </summary>
public interface IProjectRuleRepository
{
    /// <summary>
    /// Возвращает полный каталог правил анализа.
    /// </summary>
    Task<IReadOnlyList<AnalysisRule>> GetAllRulesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает правило анализа по идентификатору.
    /// </summary>
    Task<AnalysisRule?> GetRuleByIdAsync(int ruleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает все настройки правил для указанного проекта.
    /// </summary>
    Task<IReadOnlyList<ProjectRuleSetting>> GetSettingsByProjectIdAsync(int projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Возвращает настройку правила для проекта по составному ключу (ProjectId, RuleId).
    /// </summary>
    Task<ProjectRuleSetting?> GetSettingAsync(int projectId, int ruleId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Добавляет новую настройку правила для проекта.
    /// </summary>
    Task AddSettingAsync(ProjectRuleSetting setting, CancellationToken cancellationToken = default);

    /// <summary>
    /// Обновляет существующую настройку правила для проекта.
    /// </summary>
    Task UpdateSettingAsync(ProjectRuleSetting setting, CancellationToken cancellationToken = default);
}
