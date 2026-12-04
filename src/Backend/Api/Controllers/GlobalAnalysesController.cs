using System.Security.Claims;
using Api.Common;
using Application.DTOs;
using Application.Services;
using Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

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
                Items = items.Select(MapResultToDto).ToList(),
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
        Results = analysis.Results.Select(MapResultToDto).ToList()
    };

    private static AnalysisResultDto MapResultToDto(AnalysisResult result) => new()
    {
        Id = result.Id,
        Severity = result.Severity,
        AnalyzerType = result.AnalysisRule.AnalyzerType,
        FilePath = result.FilePath,
        LineNumber = result.LineNumber,
        Rule = result.Rule,
        Message = result.Message,
        Recommendation = result.Recommendation
    };
}
