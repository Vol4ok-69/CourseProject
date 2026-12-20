using NetScope.Backend.Api.Common;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Exceptions;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace NetScope.Backend.Api.Controllers;

/// <summary>
/// Контроллер для работы с анализами на уровне проекта.
/// </summary>
/// <param name="analysisService">Сервис анализа и очереди.</param>
/// <param name="commitService">Сервис работы с коммитами.</param>
/// <param name="projectService">Сервис работы с проектами.</param>
[Authorize]
[ApiController]
[Route("api/projects/{projectSelector}/analyses")]
[Produces("application/json")]
public class ProjectAnalysesController(
    AnalysisService analysisService,
    CommitService commitService,
    ProjectService projectService) : ControllerBase
{
    /// <summary>
    /// Возвращает историю анализов проекта с постраничной пагинацией.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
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
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PagedResultDto<AnalysisSummaryDto>>> GetByProjectId(
        string projectSelector,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var isAdmin = User.IsInRole("Admin");
        var projectResolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
        if (!projectResolution.IsSuccess)
            return ApiProblemDetails.FromResolution(this, projectResolution);

        var projectId = projectResolution.Value!.Id;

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
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Полные сведения об анализе.</returns>
    [HttpGet("latest")]
    [ProducesResponseType(typeof(AnalysisDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AnalysisDto>> GetLatest(
        string projectSelector,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var isAdmin = User.IsInRole("Admin");
        var projectResolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
        if (!projectResolution.IsSuccess)
            return ApiProblemDetails.FromResolution(this, projectResolution);

        var projectId = projectResolution.Value!.Id;

        var analysis = await analysisService.GetLatestByProjectIdAsync(projectId, cancellationToken);
        if (analysis is null)
            return ApiProblemDetails.Create(this, StatusCodes.Status404NotFound, "Ресурс не найден", "Анализ для проекта не найден.", ApiErrorCodes.AnalysisNotFound);

        return Ok(MapToDto(analysis));
    }

    /// <summary>
    /// Возвращает анализ проекта по идентификатору, включая результаты.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="analysisId">Идентификатор анализа.</param>
    /// <param name="cancellationToken">Токен отмены.</param>
    /// <returns>Полные сведения об анализе.</returns>
    [HttpGet("{analysisId:int}")]
    [ProducesResponseType(typeof(AnalysisDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AnalysisDto>> GetById(
        string projectSelector,
        int analysisId,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var isAdmin = User.IsInRole("Admin");
        var projectResolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
        if (!projectResolution.IsSuccess)
            return ApiProblemDetails.FromResolution(this, projectResolution);

        var projectId = projectResolution.Value!.Id;

        var analysis = await analysisService.GetByIdForProjectAsync(analysisId, projectId, cancellationToken);
        if (analysis is null)
            return NotFound();

        return Ok(MapToDto(analysis));
    }

    /// <summary>
    /// Сравнивает два завершённых анализа проекта:
    /// по паре идентификаторов анализов, с предыдущим завершённым анализом проекта либо по паре коммитов.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="baseAnalysisId">Идентификатор базового анализа.</param>
    /// <param name="targetAnalysisId">Идентификатор целевого анализа.</param>
    /// <param name="baseCommit">Селектор базового коммита.</param>
    /// <param name="targetCommit">Селектор целевого коммита.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Результат сравнения двух отчётов анализа.</returns>
    [HttpGet("compare", Name = "ProjectAnalyses_Compare")]
    [ProducesResponseType(typeof(AnalysisComparisonDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AnalysisComparisonDto>> Compare(
        string projectSelector,
        [FromQuery] int? baseAnalysisId = null,
        [FromQuery] int? targetAnalysisId = null,
        [FromQuery] string? baseCommit = null,
        [FromQuery] string? targetCommit = null,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var isAdmin = User.IsInRole("Admin");
        var projectResolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
        if (!projectResolution.IsSuccess)
            return ApiProblemDetails.FromResolution(this, projectResolution);

        var projectId = projectResolution.Value!.Id;
        var hasAnalysisParams = baseAnalysisId.HasValue || targetAnalysisId.HasValue;
        var hasBaseCommit = !string.IsNullOrWhiteSpace(baseCommit);
        var hasTargetCommit = !string.IsNullOrWhiteSpace(targetCommit);
        var hasAnyCommitParam = baseCommit is not null || targetCommit is not null;

        if (hasAnalysisParams && hasAnyCommitParam)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Ошибка валидации",
                "Нельзя смешивать параметры анализов и коммитов.",
                ApiErrorCodes.ValidationFailed);
        }

        int? baseCommitId = null;
        int? targetCommitId = null;

        if (hasAnyCommitParam)
        {
            if (!hasBaseCommit || !hasTargetCommit)
            {
                return ApiProblemDetails.Create(
                    this,
                    StatusCodes.Status400BadRequest,
                    "Ошибка валидации",
                    "Для сравнения коммитов необходимо указать оба параметра: baseCommit и targetCommit.",
                    ApiErrorCodes.ValidationFailed);
            }

            var baseCommitResolution = await commitService.ResolveCommitAsync(projectId, baseCommit!.Trim(), cancellationToken);
            if (!baseCommitResolution.IsSuccess)
                return ApiProblemDetails.FromResolution(this, baseCommitResolution);

            var targetCommitResolution = await commitService.ResolveCommitAsync(projectId, targetCommit!.Trim(), cancellationToken);
            if (!targetCommitResolution.IsSuccess)
                return ApiProblemDetails.FromResolution(this, targetCommitResolution);

            baseCommitId = baseCommitResolution.Value!.Id;
            targetCommitId = targetCommitResolution.Value!.Id;

            if (baseCommitId == targetCommitId)
            {
                return ApiProblemDetails.Create(
                    this,
                    StatusCodes.Status400BadRequest,
                    "Ошибка валидации",
                    "Нельзя сравнивать коммит сам с собой.",
                    ApiErrorCodes.ValidationFailed);
            }
        }

        var result = await analysisService.CompareAsync(
            projectId,
            baseAnalysisId,
            targetAnalysisId,
            baseCommitId,
            targetCommitId,
            cancellationToken);

        return result.Outcome switch
        {
            AnalysisComparisonOutcome.Success => Ok(result.Comparison!),
            AnalysisComparisonOutcome.InvalidParameters => ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Ошибка валидации",
                result.ErrorDetail!,
                ApiErrorCodes.ValidationFailed),
            AnalysisComparisonOutcome.NotFound => ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                result.ErrorDetail!,
                ApiErrorCodes.AnalysisNotFound),
            AnalysisComparisonOutcome.NotCompleted => ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт данных",
                result.ErrorDetail!,
                ApiErrorCodes.AnalysisNotCompleted),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    /// <summary>
    /// Создаёт задачу анализа на уровне проекта.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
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
        string projectSelector,
        CreateProjectAnalysisDto dto,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var isAdmin = User.IsInRole("Admin");
        var projectResolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
        if (!projectResolution.IsSuccess)
            return ApiProblemDetails.FromResolution(this, projectResolution);

        var projectId = projectResolution.Value!.Id;

        Commit? commit = null;

        if (dto.CommitId.HasValue || !string.IsNullOrWhiteSpace(dto.CommitHash))
        {
            var commitSelector = dto.CommitId.HasValue
                ? dto.CommitId.Value.ToString()
                : dto.CommitHash!;

            var commitResolution = await commitService.ResolveCommitAsync(projectId, commitSelector, cancellationToken);
            if (!commitResolution.IsSuccess)
                return ApiProblemDetails.FromResolution(this, commitResolution);

            commit = commitResolution.Value!;
        }
        else
        {
            commit = await commitService.GetLatestByProjectIdAsync(projectId, cancellationToken);
            if (commit is null)
                return ApiProblemDetails.Create(this, StatusCodes.Status404NotFound, "Ресурс не найден", "В проекте отсутствуют коммиты.", ApiErrorCodes.NoCommitsInProject);
        }

        try
        {
            var analysis = await analysisService.EnqueueAsync(commit.Id, cancellationToken);
            return AcceptedAtAction(nameof(GetById), new { projectSelector = projectId, analysisId = analysis.Id }, MapToDto(analysis));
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

    /// <summary>
    /// Удаляет завершённый или ошибочный анализ проекта по его идентификатору.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="analysisId">Идентификатор анализа.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    [HttpDelete("{analysisId:int}", Name = "ProjectAnalyses_Delete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(
        string projectSelector,
        int analysisId,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var isAdmin = User.IsInRole("Admin");
        var projectResolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
        if (!projectResolution.IsSuccess)
            return ApiProblemDetails.FromResolution(this, projectResolution);

        var projectId = projectResolution.Value!.Id;
        var outcome = await analysisService.DeleteAsync(analysisId, projectId, cancellationToken);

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
    /// Удаляет все ошибочные анализы (со статусом Failed) указанного проекта.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="status">Обязательный фильтр статуса (допускается только Failed).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Количество удалённых анализов.</returns>
    [HttpDelete(Name = "ProjectAnalyses_DeleteFailed")]
    [ProducesResponseType(typeof(DeleteAnalysesResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DeleteAnalysesResultDto>> DeleteFailed(
        string projectSelector,
        [FromQuery] AnalysisStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
            return Unauthorized();

        var isAdmin = User.IsInRole("Admin");
        var projectResolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
        if (!projectResolution.IsSuccess)
            return ApiProblemDetails.FromResolution(this, projectResolution);

        if (status != AnalysisStatus.Failed)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Ошибка валидации",
                "Для массовой очистки укажите параметр status=Failed.",
                ApiErrorCodes.ValidationFailed);
        }

        var projectId = projectResolution.Value!.Id;
        var deletedCount = await analysisService.DeleteFailedByProjectAsync(projectId, cancellationToken);
        return Ok(new DeleteAnalysesResultDto(deletedCount));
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
                ColumnNumber = result.ColumnNumber,
                DiagnosticCode = result.DiagnosticCode,
                Rule = result.Rule,
                Message = result.Message,
                Severity = result.Severity,
                Recommendation = result.Recommendation,
                AnalyzerType = result.AnalysisRule?.AnalyzerType ?? throw new InvalidOperationException($"AnalysisResult {result.Id} has no associated AnalysisRule.")
            })]
        };
    }
}
