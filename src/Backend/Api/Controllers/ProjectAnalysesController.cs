using Api.Common;
using Application.DTOs;
using Application.Exceptions;
using Application.Services;
using Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Api.Controllers;

/// <summary>
/// Контроллер для работы с анализами на уровне проекта.
/// </summary>
/// <param name="analysisService">Сервис анализа и очереди.</param>
/// <param name="commitService">Сервис работы с коммитами.</param>
/// <param name="projectService">Сервис работы с проектами.</param>
[Authorize]
[ApiController]
[Route("api/projects/{projectId:int}/analyses")]
[Produces("application/json")]
public class ProjectAnalysesController(
    AnalysisService analysisService,
    CommitService commitService,
    ProjectService projectService) : ControllerBase
{
    /// <summary>
    /// Возвращает историю анализов проекта с постраничной пагинацией.
    /// </summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="page">Номер страницы.</param>
    /// <param name="pageSize">Размер страницы.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Страница кратких сведений об анализах.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResultDto<AnalysisSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResultDto<AnalysisSummaryDto>>> GetByProjectId(
        int projectId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var project = await projectService.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
            return NotFound();

        var isAdmin = User.IsInRole("Admin");
        if (project.OwnerId != userId && !isAdmin)
            return Forbid();

        if (page < 1)
            return ApiProblemDetails.Create(this, StatusCodes.Status400BadRequest, "Ошибка валидации", "Номер страницы (page) должен быть больше или равен 1.", ApiErrorCodes.ValidationFailed);

        if (pageSize < 1)
            return ApiProblemDetails.Create(this, StatusCodes.Status400BadRequest, "Ошибка валидации", "Размер страницы (pageSize) должен быть больше или равен 1.", ApiErrorCodes.ValidationFailed);

        var actualPageSize = Math.Min(pageSize, 100);
        var (analyses, totalCount) = await analysisService.GetByProjectIdAsync(projectId, page, actualPageSize, cancellationToken);

        var summaryDtos = analyses.Select(analysis => new AnalysisSummaryDto
        {
            Id = analysis.Id,
            CommitId = analysis.CommitId,
            CommitHash = analysis.Commit!.CommitHash,
            CommitDate = analysis.Commit.CommitDate,
            Status = analysis.Status,
            CreatedAt = analysis.CreatedAt,
            StartedAt = analysis.StartedAt,
            CompletedAt = analysis.CompletedAt,
            ErrorMessage = analysis.ErrorMessage
        }).ToList();

        return Ok(new PagedResultDto<AnalysisSummaryDto>(summaryDtos, totalCount, page, actualPageSize));
    }

    /// <summary>
    /// Возвращает последний анализ проекта, включая результаты.
    /// </summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Полные сведения об анализе.</returns>
    [HttpGet("latest")]
    [ProducesResponseType(typeof(AnalysisDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AnalysisDto>> GetLatest(
        int projectId,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var project = await projectService.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
            return NotFound();

        var isAdmin = User.IsInRole("Admin");
        if (project.OwnerId != userId && !isAdmin)
            return Forbid();

        var analysis = await analysisService.GetLatestByProjectIdAsync(projectId, cancellationToken);
        if (analysis is null)
            return ApiProblemDetails.Create(this, StatusCodes.Status404NotFound, "Ресурс не найден", "Анализ для проекта не найден.", ApiErrorCodes.AnalysisNotFound);

        return Ok(MapToDto(analysis));
    }

    /// <summary>
    /// Возвращает анализ проекта по идентификатору, включая результаты.
    /// </summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="analysisId">Идентификатор анализа.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Полные сведения об анализе.</returns>
    [HttpGet("{analysisId:int}")]
    [ProducesResponseType(typeof(AnalysisDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AnalysisDto>> GetById(
        int projectId,
        int analysisId,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var project = await projectService.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
            return NotFound();

        var isAdmin = User.IsInRole("Admin");
        if (project.OwnerId != userId && !isAdmin)
            return Forbid();

        var analysis = await analysisService.GetByIdForProjectAsync(analysisId, projectId, cancellationToken);
        if (analysis is null)
            return NotFound();

        return Ok(MapToDto(analysis));
    }

    /// <summary>
    /// Создаёт задачу анализа на уровне проекта.
    /// </summary>
    /// <param name="projectId">Идентификатор проекта.</param>
    /// <param name="dto">Параметры выбора коммита.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Созданная задача анализа.</returns>
    [HttpPost]
    [ProducesResponseType(typeof(AnalysisDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AnalysisDto>> Create(
        int projectId,
        CreateProjectAnalysisDto dto,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var project = await projectService.GetByIdAsync(projectId, cancellationToken);
        if (project is null)
            return NotFound();

        var isAdmin = User.IsInRole("Admin");
        if (project.OwnerId != userId && !isAdmin)
            return Forbid();

        Commit? commit = null;

        if (dto.CommitId.HasValue)
        {
            commit = await commitService.GetByIdAsync(dto.CommitId.Value, cancellationToken);
            if (commit is null || commit.ProjectId != projectId)
                return NotFound();
        }
        else if (!string.IsNullOrWhiteSpace(dto.CommitHash))
        {
            var normalizedHash = dto.CommitHash.Trim().ToLowerInvariant();
            commit = await commitService.GetByHashAsync(projectId, normalizedHash, cancellationToken);

            if (commit is null)
            {
                var candidates = await commitService.FindByHashPrefixAsync(projectId, normalizedHash, 2, cancellationToken);
                if (candidates.Count == 0)
                    return NotFound();

                if (candidates.Count > 1)
                    return ApiProblemDetails.Create(this, StatusCodes.Status409Conflict, "Конфликт данных", "Указанный префикс хэша коммита соответствует нескольким коммитам проекта.", ApiErrorCodes.CommitHashAmbiguous);

                commit = candidates[0];
            }
        }
        else
        {
            commit = await commitService.GetLatestByProjectIdAsync(projectId, cancellationToken);
            if (commit is null)
                return ApiProblemDetails.Create(this, StatusCodes.Status404NotFound, "Ресурс не найден", "В проекте отсутствуют коммиты.", ApiErrorCodes.NoCommitsInProject);
        }

        if (commit is null)
            return NotFound();

        try
        {
            var analysis = await analysisService.EnqueueAsync(commit.Id, cancellationToken);
            return AcceptedAtAction(nameof(GetById), new { projectId, analysisId = analysis.Id }, MapToDto(analysis));
        }
        catch (AnalysisAlreadyQueuedException exception)
        {
            return ApiProblemDetails.Create(this, StatusCodes.Status409Conflict, "Конфликт данных", exception.Message, ApiErrorCodes.AnalysisAlreadyQueued);
        }
        catch (InvalidOperationException exception) when (exception.Message == AnalysisAlreadyQueuedException.DefaultMessage)
        {
            return ApiProblemDetails.Create(this, StatusCodes.Status409Conflict, "Конфликт данных", exception.Message, ApiErrorCodes.AnalysisAlreadyQueued);
        }
    }

    private static AnalysisDto MapToDto(Domain.Entities.Analysis analysis)
    {
        return new AnalysisDto
        {
            Id = analysis.Id,
            CommitId = analysis.CommitId,
            Status = analysis.Status,
            CreatedAt = analysis.CreatedAt,
            StartedAt = analysis.StartedAt,
            CompletedAt = analysis.CompletedAt,
            ErrorMessage = analysis.ErrorMessage,
            Results = [.. analysis.Results.Select(result => new AnalysisResultDto
            {
                Id = result.Id,
                FilePath = result.FilePath,
                LineNumber = result.LineNumber,
                Rule = result.Rule,
                Message = result.Message,
                Severity = result.Severity,
                Recommendation = result.Recommendation,
                AnalyzerType = result.AnalysisRule?.AnalyzerType ?? throw new InvalidOperationException($"AnalysisResult {result.Id} has no associated AnalysisRule.")
            })]
        };
    }
}
