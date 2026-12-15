using NetScope.Backend.Api.Common;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace NetScope.Backend.Api.Controllers;

/// <summary>
/// Контроллер управления настройками правил анализа проекта.
/// </summary>
/// <param name="projectRuleService">Сервис управления настройками правил проекта.</param>
/// <param name="projectService">Сервис работы с проектами.</param>
[Authorize]
[ApiController]
[Route("api/projects/{projectSelector}/rules")]
[Produces("application/json")]
public class ProjectRulesController(
    ProjectRuleService projectRuleService,
    ProjectService projectService) : ControllerBase
{
    /// <summary>
    /// Возвращает каталог правил анализа вместе с текущими настройками включения для проекта.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Список правил анализа с состоянием включения в проекте.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ProjectRuleDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<IReadOnlyList<ProjectRuleDto>>> GetRules(string projectSelector, CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var isAdmin = User.IsInRole("Admin");
        var projectResolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
        if (!projectResolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, projectResolution);
        }

        var rules = await projectRuleService.GetProjectRulesAsync(projectResolution.Value!.Id, cancellationToken);
        return Ok(rules);
    }

    /// <summary>
    /// Возвращает отдельное правило анализа по его идентификатору с проверкой прав доступа к проекту.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="ruleId">Идентификатор правила анализа.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    [HttpGet("{ruleId:int}")]
    [ProducesResponseType(typeof(ProjectRuleDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectRuleDto>> GetRuleById(string projectSelector, int ruleId, CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var isAdmin = User.IsInRole("Admin");
        var projectResolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
        if (!projectResolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, projectResolution);
        }

        var rule = await projectRuleService.GetProjectRuleByIdAsync(projectResolution.Value!.Id, ruleId, cancellationToken);
        if (rule is null)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                "Правило анализа не найдено.",
                ApiErrorCodes.RuleNotFound);
        }

        return Ok(rule);
    }

    /// <summary>
    /// Возвращает правило анализа по его идентификатору.
    /// </summary>
    /// <param name="ruleId">Идентификатор правила анализа.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Данные правила анализа.</returns>
    [Authorize]
    [HttpGet("~/api/rules/{ruleId:int}")]
    [ProducesResponseType(typeof(AnalysisRuleDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AnalysisRuleDto>> GetRuleByIdGlobal(int ruleId, CancellationToken cancellationToken = default)
    {
        var rule = await projectRuleService.GetAnalysisRuleByIdAsync(ruleId, cancellationToken);
        if (rule is null)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                "Правило анализа не найдено.",
                ApiErrorCodes.RuleNotFound);
        }

        return Ok(rule);
    }


    /// <summary>
    /// Включает или отключает правило анализа для выбранного проекта.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="ruleId">Идентификатор правила анализа.</param>
    /// <param name="dto">Новое состояние включения правила.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Обновлённое правило анализа с состоянием включения в проекте.</returns>
    [HttpPut("{ruleId:int}")]
    [ProducesResponseType(typeof(ProjectRuleDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectRuleDto>> UpdateRule(
        string projectSelector,
        int ruleId,
        [FromBody] UpdateProjectRuleDto dto,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var isAdmin = User.IsInRole("Admin");
        var projectResolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
        if (!projectResolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, projectResolution);
        }

        var updateResult = await projectRuleService.UpdateProjectRuleAsync(
            projectResolution.Value!.Id,
            ruleId,
            dto,
            cancellationToken);

        if (updateResult.IsNotFound)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                "Правило анализа не найдено.",
                ApiErrorCodes.RuleNotFound);
        }

        if (updateResult.IsValidationFailed)
        {
            var validationProblem = new ValidationProblemDetails(
                updateResult.ValidationErrors.ToDictionary(k => k.Key, v => v.Value))
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Ошибка валидации входных данных",
                Detail = "Параметры конфигурации правила содержат некорректные значения.",
                Instance = HttpContext?.Request?.Path.Value ?? string.Empty,
                Type = "https://httpstatuses.com/400"
            };

            validationProblem.Extensions["code"] = ApiErrorCodes.ValidationFailed;
            validationProblem.Extensions["traceId"] = HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString();

            return new BadRequestObjectResult(validationProblem)
            {
                ContentTypes = { "application/problem+json" }
            };
        }

        return Ok(updateResult.Rule);
    }
}
