using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Interfaces.Repositories;

namespace NetScope.Backend.Application.Services;

/// <summary>
/// Сервис формирования агрегированной сводки для главной страницы (dashboard).
/// </summary>
public class DashboardService(IDashboardReadRepository dashboardReadRepository)
{
    /// <summary>
    /// Возвращает сводку проектов, анализов и замечаний с учётом роли пользователя.
    /// </summary>
    public Task<DashboardOverviewDto> GetOverviewAsync(
        int userId,
        bool isAdmin,
        bool all,
        CancellationToken cancellationToken = default)
    {
        var ownerId = isAdmin && all ? (int?)null : userId;
        return dashboardReadRepository.GetOverviewAsync(ownerId, cancellationToken);
    }
}
