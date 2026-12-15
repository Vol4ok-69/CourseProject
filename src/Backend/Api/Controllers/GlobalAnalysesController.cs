using System.Globalization;
using System.Security.Claims;
using NetScope.Backend.Api.Common;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace NetScope.Backend.Api.Controllers;

/// <summary>
/// Глобальный доступ к анализам и результатам анализа по их идентификаторам, а также серверная фильтрация результатов.
/// </summary>
[Authorize]
[ApiController]
[Produces("application/json")]
public class GlobalAnalysesController(
    AnalysisService analysisService,
    ProjectService projectService) : ControllerBase
{
    private const int MaxPageSize = 100;

    /// <summary>
    /// Возвращает глобальный пагинированный список анализов, доступных пользователю, с агрегатами замечаний.
    /// </summary>
    /// <param name="projectId">Опциональный фильтр по идентификатору проекта.</param>
    /// <param name="status">Опциональный фильтр по статусу анализа.</param>
    /// <param name="all">Для администратора позволяет просматривать анализы всех пользователей.</param>
    /// <param name="page">Номер страницы (начиная с 1).</param>
    /// <param name="pageSize">Размер страницы (от 1 до 100).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    [HttpGet("api/analyses")]
    [ProducesResponseType(typeof(PagedResultDto<GlobalAnalysisListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResultDto<GlobalAnalysisListItemDto>>> GetAll(
        [FromQuery] int? projectId = null,
        [FromQuery] AnalysisStatus? status = null,
        [FromQuery] bool all = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        if (page < 1 || pageSize < 1)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Некорректные параметры пагинации",
                "Номер страницы и размер страницы должны быть больше 0.",
                ApiErrorCodes.ValidationFailed);
        }

        if (projectId.HasValue && projectId.Value <= 0)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Ошибка валидации входных данных",
                "Идентификатор проекта должен быть положительным целым числом.",
                ApiErrorCodes.ValidationFailed);
        }

        var actualPageSize = Math.Min(pageSize, MaxPageSize);
        var isAdmin = User.IsInRole("Admin");

        int? ownerFilter;
        int? projectFilter = null;

        if (projectId.HasValue)
        {
            var projectResolution = await projectService.ResolveProjectAsync(
                projectId.Value.ToString(CultureInfo.InvariantCulture),
                userId,
                isAdmin,
                cancellationToken);

            if (!projectResolution.IsSuccess)
            {
                return ApiProblemDetails.FromResolution(this, projectResolution);
            }

            ownerFilter = null;
            projectFilter = projectResolution.Value!.Id;
        }
        else
        {
            ownerFilter = isAdmin && all ? null : userId;
        }

        var (items, totalCount) = await analysisService.GetGlobalPagedAsync(
            ownerFilter,
            projectFilter,
            status,
            page,
            actualPageSize,
            cancellationToken);

        return Ok(new PagedResultDto<GlobalAnalysisListItemDto>(items, totalCount, page, actualPageSize));
    }
    /// <summary>
    /// Возвращает полный анализ по его идентификатору с проверкой прав доступа к проекту.
    /// </summary>
    /// <param name="analysisId">Идентификатор анализа.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    [HttpGet("api/analyses/{analysisId:int}")]
    [ProducesResponseType(typeof(AnalysisDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AnalysisDto>> GetAnalysisById(
        int analysisId,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var analysis = await analysisService.GetByIdAsync(analysisId, cancellationToken);
        if (analysis is null)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                "Анализ не найден.",
                ApiErrorCodes.AnalysisNotFound);
        }

        var isAdmin = User.IsInRole("Admin");
        var projectResolution = await projectService.ResolveProjectAsync(
            analysis.Commit.ProjectId.ToString(),
            userId,
            isAdmin,
            cancellationToken);

        if (!projectResolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, projectResolution);
        }

        return Ok(MapToDto(analysis));
    }

    /// <summary>
    /// Удаляет завершённый или ошибочный анализ по его идентификатору с проверкой прав доступа к проекту.
    /// </summary>
    /// <param name="analysisId">Идентификатор анализа.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    [HttpDelete("api/analyses/{analysisId:int}", Name = "GlobalAnalyses_Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteAnalysis(
        int analysisId,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var projectId = await analysisService.GetProjectIdByAnalysisIdAsync(analysisId, cancellationToken);
        if (projectId is null)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                "Анализ не найден.",
                ApiErrorCodes.AnalysisNotFound);
        }

        var isAdmin = User.IsInRole("Admin");
        var projectResolution = await projectService.ResolveProjectAsync(
            projectId.Value.ToString(CultureInfo.InvariantCulture),
            userId,
            isAdmin,
            cancellationToken);

        if (!projectResolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, projectResolution);
        }

        var outcome = await analysisService.DeleteAsync(analysisId, projectId.Value, cancellationToken);
        return outcome switch
        {
            AnalysisDeleteOutcome.Deleted => NoContent(),
            AnalysisDeleteOutcome.NotFound => ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                "Анализ не найден.",
                ApiErrorCodes.AnalysisNotFound),
            AnalysisDeleteOutcome.InProgress => ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт данных",
                "Нельзя удалить анализ, пока он находится в очереди или выполняется.",
                ApiErrorCodes.AnalysisInProgress),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>
    /// Возвращает отдельный результат анализа по его идентификатору с проверкой прав доступа к проекту.
    /// </summary>
    /// <param name="resultId">Идентификатор результата анализа.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    [HttpGet("api/analysis-results/{resultId:int}")]
    [ProducesResponseType(typeof(AnalysisResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AnalysisResultDto>> GetResultById(
        int resultId,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var result = await analysisService.GetResultByIdAsync(resultId, cancellationToken);
        if (result is null)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                "Результат анализа не найден.",
                ApiErrorCodes.AnalysisNotFound);
        }

        var isAdmin = User.IsInRole("Admin");
        var projectResolution = await projectService.ResolveProjectAsync(
            result.Analysis.Commit.ProjectId.ToString(),
            userId,
            isAdmin,
            cancellationToken);

        if (!projectResolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, projectResolution);
        }

        return Ok(MapResultToDto(result));
    }

    /// <summary>
    /// Выполняет серверную фильтрацию, сортировку и пагинацию результатов анализа через HTTP QUERY.
    /// </summary>
    /// <param name="analysisId">Идентификатор анализа.</param>
    /// <param name="query">Параметры фильтрации, сортировки и пагинации.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    [AcceptVerbs("QUERY", Route = "api/analyses/{analysisId:int}/results")]
    [ProducesResponseType(typeof(PagedResultDto<AnalysisResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResultDto<AnalysisResultDto>>> QueryResults(
        int analysisId,
        [FromBody] AnalysisResultsQueryDto? query,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var projectId = await analysisService.GetProjectIdByAnalysisIdAsync(analysisId, cancellationToken);
        if (projectId is null)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                "Анализ не найден.",
                ApiErrorCodes.AnalysisNotFound);
        }

        var isAdmin = User.IsInRole("Admin");
        var projectResolution = await projectService.ResolveProjectAsync(
            projectId.Value.ToString(),
            userId,
            isAdmin,
            cancellationToken);

        if (!projectResolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, projectResolution);
        }

        var effectiveQuery = query ?? new AnalysisResultsQueryDto();

        try
        {
            var (items, totalCount) = await analysisService.QueryResultsAsync(analysisId, effectiveQuery, cancellationToken);
            return Ok(new PagedResultDto<AnalysisResultDto>
            {
                Items = [.. items.Select(MapResultToDto)],
                Page = effectiveQuery.Page,
                PageSize = effectiveQuery.PageSize,
                TotalCount = totalCount
            });
        }
        catch (ArgumentException exception)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Ошибка валидации входных данных",
                exception.Message,
                ApiErrorCodes.ValidationFailed);
        }
    }

    private static AnalysisDto MapToDto(Analysis analysis) => new()
    {
        Id = analysis.Id,
        CommitId = analysis.CommitId,
        Status = analysis.Status,
        CreatedAt = analysis.CreatedAt,
        StartedAt = analysis.StartedAt,
        CompletedAt = analysis.CompletedAt,
        ErrorMessage = analysis.ErrorMessage,
        Results = [.. analysis.Results.Select(MapResultToDto)]
    };

    private static AnalysisResultDto MapResultToDto(AnalysisResult result) => new()
    {
        Id = result.Id,
        Severity = result.Severity,
        AnalyzerType = result.AnalysisRule.AnalyzerType,
        FilePath = result.FilePath,
        LineNumber = result.LineNumber,
        ColumnNumber = result.ColumnNumber,
        DiagnosticCode = result.DiagnosticCode,
        Rule = result.Rule,
        Message = result.Message,
        Recommendation = result.Recommendation
    };
}
