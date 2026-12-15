using System.Security.Claims;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace NetScope.Backend.Api.Controllers;

/// <summary>
/// Предоставляет агрегированную сводку для главной страницы (dashboard) клиента.
/// </summary>
[Authorize]
[ApiController]
[Route("api/dashboard")]
[Produces("application/json")]
public class DashboardController(DashboardService dashboardService) : ControllerBase
{
    /// <summary>
    /// Возвращает сводку по проектам, анализам и замечаниям из последних анализов каждого проекта.
    /// </summary>
    /// <param name="all">Для администратора позволяет агрегировать данные по всем пользователям.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    [HttpGet("overview")]
    [ProducesResponseType(typeof(DashboardOverviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<DashboardOverviewDto>> GetOverview(
        [FromQuery] bool all = false,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var isAdmin = User.IsInRole("Admin");
        var overview = await dashboardService.GetOverviewAsync(userId, isAdmin, all, cancellationToken);
        return Ok(overview);
    }
}
