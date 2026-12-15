using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace NetScope.Backend.Infrastructure.Repository;

public class ProjectRuleRepository(AppDbContext context) : IProjectRuleRepository
{
    public async Task<IReadOnlyList<AnalysisRule>> GetAllRulesAsync(CancellationToken cancellationToken = default)
    {
        return await context.AnalysisRules
            .AsNoTracking()
            .OrderBy(r => r.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<AnalysisRule?> GetRuleByIdAsync(int ruleId, CancellationToken cancellationToken = default)
    {
        return await context.AnalysisRules
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == ruleId, cancellationToken);
    }

    public async Task<IReadOnlyList<ProjectRuleSetting>> GetSettingsByProjectIdAsync(int projectId, CancellationToken cancellationToken = default)
    {
        return await context.ProjectRuleSettings
            .AsNoTracking()
            .Where(s => s.ProjectId == projectId)
            .ToListAsync(cancellationToken);
    }

    public async Task<ProjectRuleSetting?> GetSettingAsync(int projectId, int ruleId, CancellationToken cancellationToken = default)
    {
        return await context.ProjectRuleSettings
            .FirstOrDefaultAsync(s => s.ProjectId == projectId && s.RuleId == ruleId, cancellationToken);
    }

    public async Task AddSettingAsync(ProjectRuleSetting setting, CancellationToken cancellationToken = default)
    {
        await context.ProjectRuleSettings.AddAsync(setting, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateSettingAsync(ProjectRuleSetting setting, CancellationToken cancellationToken = default)
    {
        await context.SaveChangesAsync(cancellationToken);
    }
}
