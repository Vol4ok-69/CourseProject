using NetScope.Backend.Application.DTOs;

namespace NetScope.Backend.Application.Interfaces.Repositories;

/// <summary>
/// Контракт чтения агрегированной сводки для главной страницы (dashboard).
/// </summary>
public interface IDashboardReadRepository
{
    /// <summary>
    /// Возвращает сводку по проектам и анализам.
    /// При <paramref name="ownerId"/> равном <c>null</c> данные агрегируются по всем проектам.
    /// </summary>
    Task<DashboardOverviewDto> GetOverviewAsync(int? ownerId, CancellationToken cancellationToken = default);
}
