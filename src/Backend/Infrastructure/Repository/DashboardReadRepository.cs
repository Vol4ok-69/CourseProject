using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace NetScope.Backend.Infrastructure.Repository;

/// <summary>
/// Реализация чтения агрегированной сводки для главной страницы (dashboard) без N+1 запросов.
/// Совместима с PostgreSQL 17 и SQLite.
/// </summary>
public sealed class DashboardReadRepository(
    AppDbContext context,
    IAnalysisRepository analysisRepository) : IDashboardReadRepository
{
    private const int RecentProjectsLimit = 6;
    private const int RecentAnalysesLimit = 10;

    public async Task<DashboardOverviewDto> GetOverviewAsync(
        int? ownerId,
        CancellationToken cancellationToken = default)
    {
        var projectsQuery = context.Projects.AsNoTracking();
        if (ownerId.HasValue)
        {
            projectsQuery = projectsQuery.Where(p => p.OwnerId == ownerId.Value);
        }

        var projects = await projectsQuery
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.RepoUrl,
                p.OwnerId,
                p.LastSyncedBranch,
                p.LastSyncedAt
            })
            .ToListAsync(cancellationToken);

        if (projects.Count == 0)
        {
            return new DashboardOverviewDto();
        }

        var projectIds = projects.Select(p => p.Id).ToList();

        var analysesMeta = await context.Analyses
            .AsNoTracking()
            .Where(a => projectIds.Contains(a.Commit.ProjectId))
            .Select(a => new
            {
                a.Id,
                ProjectId = a.Commit.ProjectId,
                a.Status,
                a.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var analysesByProject = analysesMeta
            .GroupBy(a => a.ProjectId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var latestByProject = analysesByProject.ToDictionary(
            kvp => kvp.Key,
            kvp => kvp.Value
                .OrderByDescending(a => a.CreatedAt)
                .ThenByDescending(a => a.Id)
                .First());

        var latestAnalysisIds = latestByProject.Values.Select(a => a.Id).ToList();

        var latestSeverityCounts = latestAnalysisIds.Count == 0
            ? []
            : await context.AnalysisResults
                .AsNoTracking()
                .Where(r => latestAnalysisIds.Contains(r.AnalysisId))
                .GroupBy(r => new { r.AnalysisId, r.Severity })
                .Select(g => new
                {
                    g.Key.AnalysisId,
                    g.Key.Severity,
                    Count = g.Count()
                })
                .ToListAsync(cancellationToken);

        var countsByAnalysis = latestSeverityCounts
            .GroupBy(x => x.AnalysisId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var disabledRulesCounts = await context.ProjectRuleSettings
            .AsNoTracking()
            .Where(s => projectIds.Contains(s.ProjectId) && !s.IsEnabled)
            .GroupBy(s => s.ProjectId)
            .Select(g => new { ProjectId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ProjectId, x => x.Count, cancellationToken);

        var summary = new DashboardSummaryDto
        {
            ProjectsCount = projects.Count,
            AnalysesCount = analysesMeta.Count,
            ActiveAnalysesCount = analysesMeta.Count(a => a.Status is AnalysisStatus.Pending or AnalysisStatus.Running)
        };

        var projectItems = new List<DashboardProjectItemDto>(projects.Count);

        foreach (var project in projects)
        {
            analysesByProject.TryGetValue(project.Id, out var projectAnalyses);
            latestByProject.TryGetValue(project.Id, out var latest);

            var latestFindings = 0;
            var latestCritical = 0;

            if (latest is not null && countsByAnalysis.TryGetValue(latest.Id, out var counts))
            {
                foreach (var entry in counts)
                {
                    latestFindings += entry.Count;
                    summary.TotalFindingsCount += entry.Count;

                    switch (entry.Severity)
                    {
                        case Severity.Critical:
                            latestCritical += entry.Count;
                            summary.CriticalCount += entry.Count;
                            break;
                        case Severity.Error:
                            summary.ErrorCount += entry.Count;
                            break;
                        case Severity.Warning:
                            summary.WarningCount += entry.Count;
                            break;
                        case Severity.Info:
                            summary.InfoCount += entry.Count;
                            break;
                    }
                }
            }

            projectItems.Add(new DashboardProjectItemDto
            {
                Id = project.Id,
                Name = project.Name,
                RepoUrl = project.RepoUrl,
                OwnerId = project.OwnerId,
                AnalysesCount = projectAnalyses?.Count ?? 0,
                LatestAnalysisId = latest?.Id,
                LatestAnalysisStatus = latest?.Status,
                LatestAnalysisAt = latest?.CreatedAt,
                LatestFindingsCount = latestFindings,
                LatestCriticalCount = latestCritical,
                DisabledRulesCount = disabledRulesCounts.GetValueOrDefault(project.Id),
                LastSyncedBranch = project.LastSyncedBranch,
                LastSyncedAt = project.LastSyncedAt
            });
        }

        var recentProjects = projectItems
            .OrderByDescending(p => p.LatestAnalysisAt ?? p.LastSyncedAt)
            .ThenByDescending(p => p.Id)
            .Take(RecentProjectsLimit)
            .ToList();

        var (recentAnalyses, _) = await analysisRepository.GetGlobalPagedAsync(
            ownerId,
            projectId: null,
            status: null,
            page: 1,
            pageSize: RecentAnalysesLimit,
            cancellationToken);

        return new DashboardOverviewDto
        {
            Summary = summary,
            RecentProjects = recentProjects,
            RecentAnalyses = recentAnalyses
        };
    }
}
