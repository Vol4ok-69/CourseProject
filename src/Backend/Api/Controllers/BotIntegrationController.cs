using System.Globalization;
using NetScope.Backend.Api.Authentication;
using NetScope.Backend.Api.Common;
using NetScope.Backend.Application.Common;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Exceptions;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace NetScope.Backend.Api.Controllers;

/// <summary>
/// Предоставляет сервисные интеграционные эндпоинты для Bot-клиента NetScope.
/// </summary>
/// <remarks>
/// Все операции требуют валидного сервисного ключа в заголовке <c>X-NetScope-Bot-Key</c> (схема <c>BotApiKey</c>)
/// и положительного идентификатора внешнего Bot-пользователя в заголовке <c>X-NetScope-Bot-User-Id</c>,
/// который разрешается в активного пользователя NetScope на каждом запросе.
/// </remarks>
[ApiController]
[Authorize(Policy = BotApiKeyAuthenticationDefaults.BotPolicy)]
[EnableRateLimiting(RateLimitingPolicies.BotIntegrationPolicy)]
[Route("api/integrations/bot")]
[Produces("application/json")]
public class BotIntegrationController(
    BotAccessService botAccessService,
    ProjectService projectService,
    CommitService commitService,
    AnalysisService analysisService,
    DashboardService dashboardService,
    BotIntegrationService botIntegrationService,
    GitHubSyncService gitHubSyncService) : ControllerBase
{
    private const int MaxPageSize = 100;

    /// <summary>
    /// Возвращает постраничный список проектов пользователя NetScope, связанного с Bot-аккаунтом.
    /// </summary>
    /// <param name="page">Номер страницы (начиная с 1).</param>
    /// <param name="pageSize">Размер страницы (от 1 до 100).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Постраничный список проектов текущего связанного пользователя.</returns>
    [HttpGet("projects")]
    [ProducesResponseType(typeof(PagedResultDto<ProjectDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<PagedResultDto<ProjectDto>>> GetProjects(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var (context, authError) = await ResolveBotUserAsync(cancellationToken);
        if (authError is not null)
        {
            return authError;
        }

        if (!TryNormalizePagination(page, pageSize, out var actualPageSize, out var paginationError))
        {
            return paginationError!;
        }

        var (projects, totalCount) = await projectService.GetByOwnerIdAsync(
            context!.UserId,
            page,
            actualPageSize,
            cancellationToken);

        var projectDtos = projects.Select(MapToProjectDto).ToList();
        return Ok(new PagedResultDto<ProjectDto>(projectDtos, totalCount, page, actualPageSize));
    }

    /// <summary>
    /// Возвращает проект по селектору от имени пользователя NetScope, связанного с Bot-аккаунтом.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Данные проекта.</returns>
    [HttpGet("projects/{projectSelector}")]
    [ProducesResponseType(typeof(ProjectDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ProjectDto>> GetProject(
        string projectSelector,
        CancellationToken cancellationToken = default)
    {
        var (context, authError) = await ResolveBotUserAsync(cancellationToken);
        if (authError is not null)
        {
            return authError;
        }

        var resolution = await projectService.ResolveProjectAsync(
            projectSelector,
            context!.UserId,
            context.IsAdmin,
            cancellationToken);

        if (!resolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, resolution);
        }

        return Ok(MapToProjectDto(resolution.Value!));
    }

    /// <summary>
    /// Возвращает сводку (dashboard) по проектам, анализам и замечаниям для пользователя NetScope, связанного с Bot-аккаунтом.
    /// </summary>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Сводная статистика и последние проекты/анализы пользователя.</returns>
    [HttpGet("dashboard/overview")]
    [ProducesResponseType(typeof(DashboardOverviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<DashboardOverviewDto>> GetDashboardOverview(
        CancellationToken cancellationToken = default)
    {
        var (context, authError) = await ResolveBotUserAsync(cancellationToken);
        if (authError is not null)
        {
            return authError;
        }

        var overview = await dashboardService.GetOverviewAsync(
            context!.UserId,
            isAdmin: false,
            all: false,
            cancellationToken);

        return Ok(overview);
    }

    /// <summary>
    /// Возвращает текущее состояние привязки и настроек уведомлений Bot-аккаунта.
    /// </summary>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Состояние привязки Bot-аккаунта.</returns>
    [HttpGet("account")]
    [ProducesResponseType(typeof(BotAccountStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<BotAccountStatusDto>> GetAccountStatus(
        CancellationToken cancellationToken = default)
    {
        var (context, authError) = await ResolveBotUserAsync(cancellationToken);
        if (authError is not null)
        {
            return authError;
        }

        try
        {
            var status = await botIntegrationService.GetStatusAsync(context!.UserId, cancellationToken);
            return Ok(status);
        }
        catch (BotIntegrationException exception)
        {
            return MapBotAccountException(exception);
        }
    }

    /// <summary>
    /// Включает или отключает уведомления для привязанного Bot-аккаунта.
    /// </summary>
    /// <param name="dto">Новое состояние уведомлений.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Обновлённое состояние привязки Bot-аккаунта.</returns>
    [HttpPut("account/notifications")]
    [ProducesResponseType(typeof(BotAccountStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<BotAccountStatusDto>> UpdateNotifications(
        [FromBody] UpdateBotNotificationsDto dto,
        CancellationToken cancellationToken = default)
    {
        var (context, authError) = await ResolveBotUserAsync(cancellationToken);
        if (authError is not null)
        {
            return authError;
        }

        try
        {
            var status = await botIntegrationService.UpdateNotificationsAsync(
                context!.UserId,
                dto.IsEnabled,
                cancellationToken);

            return Ok(status);
        }
        catch (BotIntegrationException exception)
        {
            return MapBotAccountException(exception);
        }
    }

    /// <summary>
    /// Синхронизирует историю коммитов проекта с GitHub от имени пользователя NetScope, связанного с Bot-аккаунтом.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Результат синхронизации коммитов.</returns>
    [HttpPost("projects/{projectSelector}/sync")]
    [ProducesResponseType(typeof(GitHubSyncResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<GitHubSyncResultDto>> SyncProject(
        string projectSelector,
        CancellationToken cancellationToken = default)
    {
        var (context, authError) = await ResolveBotUserAsync(cancellationToken);
        if (authError is not null)
        {
            return authError;
        }

        var resolution = await projectService.ResolveProjectAsync(
            projectSelector,
            context!.UserId,
            isAdmin: false,
            cancellationToken);

        if (!resolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, resolution);
        }

        var project = resolution.Value!;

        try
        {
            var result = await gitHubSyncService.SyncAsync(project.Id, cancellationToken);
            if (result is null)
            {
                return NotFound();
            }

            return Ok(result);
        }
        catch (SyncAlreadyInProgressException exception)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт выполнения операции",
                exception.Message,
                ApiErrorCodes.SyncAlreadyInProgress);
        }
        catch (SyncCheckpointChangedException)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт выполнения операции",
                SyncCheckpointChangedException.DefaultMessage,
                ApiErrorCodes.SyncCheckpointChanged);
        }
        catch (IncompleteHistoryException)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status502BadGateway,
                "Ошибка внешнего сервиса",
                "Не удалось получить полную историю коммитов из GitHub. Повторите синхронизацию позже.",
                ApiErrorCodes.GitHubIncompleteHistory);
        }
        catch (GitHubIntegrationException exception)
        {
            return exception.Kind switch
            {
                GitHubErrorKind.TokenRequired => ApiProblemDetails.Create(
                    this,
                    StatusCodes.Status400BadRequest,
                    "Некорректный запрос",
                    exception.Message,
                    ApiErrorCodes.GitHubTokenRequired),

                GitHubErrorKind.TokenExpired => ApiProblemDetails.Create(
                    this,
                    StatusCodes.Status400BadRequest,
                    "Некорректный запрос",
                    exception.Message,
                    ApiErrorCodes.GitHubTokenExpired),

                GitHubErrorKind.InvalidRepoUrl => ApiProblemDetails.Create(
                    this,
                    StatusCodes.Status400BadRequest,
                    "Некорректный запрос",
                    exception.Message,
                    ApiErrorCodes.InvalidRepoUrl),

                GitHubErrorKind.RepoNotFound => ApiProblemDetails.Create(
                    this,
                    StatusCodes.Status404NotFound,
                    "Ресурс не найден",
                    exception.Message,
                    ApiErrorCodes.GitHubRepoNotFound),

                GitHubErrorKind.RateLimited => ApiProblemDetails.Create(
                    this,
                    StatusCodes.Status502BadGateway,
                    "Ошибка внешнего сервиса",
                    exception.Message,
                    ApiErrorCodes.GitHubRateLimited),

                GitHubErrorKind.AccessDenied => ApiProblemDetails.Create(
                    this,
                    StatusCodes.Status502BadGateway,
                    "Ошибка внешнего сервиса",
                    exception.Message,
                    ApiErrorCodes.GitHubAccessDenied),

                _ => ApiProblemDetails.Create(
                    this,
                    StatusCodes.Status502BadGateway,
                    "Ошибка внешнего сервиса",
                    exception.Message,
                    ApiErrorCodes.GitHubServiceUnavailable)
            };
        }
        catch (ArgumentException exception)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Некорректный запрос",
                exception.Message,
                ApiErrorCodes.InvalidRepoUrl);
        }
    }

    /// <summary>
    /// Возвращает постраничную историю анализов указанного проекта.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="page">Номер страницы (начиная с 1).</param>
    /// <param name="pageSize">Размер страницы (от 1 до 100).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Постраничный список сводок анализов проекта.</returns>
    [HttpGet("projects/{projectSelector}/analyses")]
    [ProducesResponseType(typeof(PagedResultDto<AnalysisSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<PagedResultDto<AnalysisSummaryDto>>> GetProjectAnalyses(
        string projectSelector,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var (context, authError) = await ResolveBotUserAsync(cancellationToken);
        if (authError is not null)
        {
            return authError;
        }

        var projectResolution = await projectService.ResolveProjectAsync(
            projectSelector,
            context!.UserId,
            context.IsAdmin,
            cancellationToken);

        if (!projectResolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, projectResolution);
        }

        if (!TryNormalizePagination(page, pageSize, out var actualPageSize, out var paginationError))
        {
            return paginationError!;
        }

        var projectId = projectResolution.Value!.Id;
        var (analyses, totalCount) = await analysisService.GetByProjectIdAsync(
            projectId,
            page,
            actualPageSize,
            cancellationToken);

        var summaryDtos = analyses.Select(MapToAnalysisSummaryDto).ToList();
        return Ok(new PagedResultDto<AnalysisSummaryDto>(summaryDtos, totalCount, page, actualPageSize));
    }

    /// <summary>
    /// Возвращает последний анализ указанного проекта, включая результаты проверок.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Полные сведения о последнем анализе проекта.</returns>
    [HttpGet("projects/{projectSelector}/analyses/latest")]
    [ProducesResponseType(typeof(AnalysisDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AnalysisDto>> GetLatestProjectAnalysis(
        string projectSelector,
        CancellationToken cancellationToken = default)
    {
        var (context, authError) = await ResolveBotUserAsync(cancellationToken);
        if (authError is not null)
        {
            return authError;
        }

        var projectResolution = await projectService.ResolveProjectAsync(
            projectSelector,
            context!.UserId,
            context.IsAdmin,
            cancellationToken);

        if (!projectResolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, projectResolution);
        }

        var projectId = projectResolution.Value!.Id;
        var analysis = await analysisService.GetLatestByProjectIdAsync(projectId, cancellationToken);
        if (analysis is null)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                "Анализ для проекта не найден.",
                ApiErrorCodes.AnalysisNotFound);
        }

        return Ok(MapToAnalysisDto(analysis));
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
    [HttpGet("projects/{projectSelector}/analyses/compare", Name = "BotIntegration_CompareProjectAnalyses")]
    [ProducesResponseType(typeof(AnalysisComparisonDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AnalysisComparisonDto>> CompareProjectAnalyses(
        string projectSelector,
        [FromQuery] int? baseAnalysisId = null,
        [FromQuery] int? targetAnalysisId = null,
        [FromQuery] string? baseCommit = null,
        [FromQuery] string? targetCommit = null,
        CancellationToken cancellationToken = default)
    {
        var (context, authError) = await ResolveBotUserAsync(cancellationToken);
        if (authError is not null)
        {
            return authError;
        }

        var projectResolution = await projectService.ResolveProjectAsync(
            projectSelector,
            context!.UserId,
            context.IsAdmin,
            cancellationToken);

        if (!projectResolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, projectResolution);
        }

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
            {
                return ApiProblemDetails.FromResolution(this, baseCommitResolution);
            }

            var targetCommitResolution = await commitService.ResolveCommitAsync(projectId, targetCommit!.Trim(), cancellationToken);
            if (!targetCommitResolution.IsSuccess)
            {
                return ApiProblemDetails.FromResolution(this, targetCommitResolution);
            }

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
    /// Возвращает конкретный анализ указанного проекта, включая результаты проверок.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="analysisId">Идентификатор анализа.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Полные сведения об анализе проекта.</returns>
    [HttpGet("projects/{projectSelector}/analyses/{analysisId:int}")]
    [ProducesResponseType(typeof(AnalysisDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AnalysisDto>> GetProjectAnalysisById(
        string projectSelector,
        int analysisId,
        CancellationToken cancellationToken = default)
    {
        var (context, authError) = await ResolveBotUserAsync(cancellationToken);
        if (authError is not null)
        {
            return authError;
        }

        var projectResolution = await projectService.ResolveProjectAsync(
            projectSelector,
            context!.UserId,
            context.IsAdmin,
            cancellationToken);

        if (!projectResolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, projectResolution);
        }

        var projectId = projectResolution.Value!.Id;
        var analysis = await analysisService.GetByIdForProjectAsync(analysisId, projectId, cancellationToken);
        if (analysis is null)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                "Анализ не найден.",
                ApiErrorCodes.AnalysisNotFound);
        }

        return Ok(MapToAnalysisDto(analysis));
    }

    /// <summary>
    /// Ставит в очередь новый анализ проекта (для выбранного или последнего коммита).
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="dto">Параметры выбора коммита для запуска анализа.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Созданная задача анализа в очереди.</returns>
    [HttpPost("projects/{projectSelector}/analyses")]
    [ProducesResponseType(typeof(AnalysisDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<AnalysisDto>> CreateProjectAnalysis(
        string projectSelector,
        [FromBody] CreateProjectAnalysisDto dto,
        CancellationToken cancellationToken = default)
    {
        var (context, authError) = await ResolveBotUserAsync(cancellationToken);
        if (authError is not null)
        {
            return authError;
        }

        var projectResolution = await projectService.ResolveProjectAsync(
            projectSelector,
            context!.UserId,
            context.IsAdmin,
            cancellationToken);

        if (!projectResolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, projectResolution);
        }

        var projectId = projectResolution.Value!.Id;
        Commit? commit;

        if (dto.CommitId.HasValue || !string.IsNullOrWhiteSpace(dto.CommitHash))
        {
            var commitSelector = dto.CommitId.HasValue
                ? dto.CommitId.Value.ToString(CultureInfo.InvariantCulture)
                : dto.CommitHash!;

            var commitResolution = await commitService.ResolveCommitAsync(
                projectId,
                commitSelector,
                cancellationToken);

            if (!commitResolution.IsSuccess)
            {
                return ApiProblemDetails.FromResolution(this, commitResolution);
            }

            commit = commitResolution.Value!;
        }
        else
        {
            commit = await commitService.GetLatestByProjectIdAsync(projectId, cancellationToken);
            if (commit is null)
            {
                return ApiProblemDetails.Create(
                    this,
                    StatusCodes.Status404NotFound,
                    "Ресурс не найден",
                    "В проекте отсутствуют коммиты.",
                    ApiErrorCodes.NoCommitsInProject);
            }
        }

        try
        {
            var analysis = await analysisService.EnqueueAsync(commit.Id, cancellationToken);
            return AcceptedAtAction(
                nameof(GetProjectAnalysisById),
                new { projectSelector = projectId, analysisId = analysis.Id },
                MapToAnalysisDto(analysis));
        }
        catch (AnalysisAlreadyQueuedException exception)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт данных",
                exception.Message,
                ApiErrorCodes.AnalysisAlreadyQueued);
        }
        catch (InvalidOperationException exception) when (exception.Message == AnalysisAlreadyQueuedException.DefaultMessage)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт данных",
                exception.Message,
                ApiErrorCodes.AnalysisAlreadyQueued);
        }
    }

    private async Task<(BotUserContext? Context, ActionResult? ErrorResult)> ResolveBotUserAsync(
        CancellationToken cancellationToken)
    {
        if (!Request.Headers.TryGetValue(BotApiKeyAuthenticationDefaults.BotUserIdHeaderName, out var headerValues)
            || headerValues.Count != 1
            || string.IsNullOrWhiteSpace(headerValues[0]))
        {
            return (null, ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Некорректный запрос",
                $"Обязательный заголовок '{BotApiKeyAuthenticationDefaults.BotUserIdHeaderName}' отсутствует или задан некорректно.",
                ApiErrorCodes.ValidationFailed));
        }

        var rawBotUserId = headerValues[0]!.Trim();

        if (!long.TryParse(rawBotUserId, NumberStyles.None, CultureInfo.InvariantCulture, out var botUserId)
            || botUserId <= 0)
        {
            return (null, ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Некорректный запрос",
                $"Заголовок '{BotApiKeyAuthenticationDefaults.BotUserIdHeaderName}' должен содержать положительное целое число.",
                ApiErrorCodes.ValidationFailed));
        }

        try
        {
            var context = await botAccessService.ResolveUserContextAsync(botUserId, cancellationToken);
            return (context, null);
        }
        catch (BotIntegrationException exception) when (exception.Kind == BotIntegrationErrorKind.BotAccountNotFound)
        {
            return (null, ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                exception.Message,
                ApiErrorCodes.BotAccountNotFound));
        }
        catch (BotIntegrationException)
        {
            return (null, ApiProblemDetails.Create(
                this,
                StatusCodes.Status500InternalServerError,
                "Внутренняя ошибка сервера",
                "Произошла ошибка при разрешении контекста Bot-пользователя.",
                ApiErrorCodes.InternalServerError));
        }
    }

    private ObjectResult MapBotAccountException(BotIntegrationException exception)
    {
        return exception.Kind switch
        {
            BotIntegrationErrorKind.UserNotFound => ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                exception.Message,
                ApiErrorCodes.UserNotFound),

            BotIntegrationErrorKind.BotAccountNotFound => ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                exception.Message,
                ApiErrorCodes.BotAccountNotFound),

            _ => ApiProblemDetails.Create(
                this,
                StatusCodes.Status500InternalServerError,
                "Внутренняя ошибка сервера",
                "Произошла внутренняя ошибка при обработке настроек Bot-аккаунта.",
                ApiErrorCodes.InternalServerError)
        };
    }

    private bool TryNormalizePagination(
        int page,
        int pageSize,
        out int actualPageSize,
        out ActionResult? errorResult)
    {
        if (page < 1 || pageSize < 1)
        {
            actualPageSize = 0;
            errorResult = ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Некорректные параметры пагинации",
                "Номер страницы и размер страницы должны быть больше 0.",
                ApiErrorCodes.ValidationFailed);
            return false;
        }

        actualPageSize = Math.Min(pageSize, MaxPageSize);

        if ((long)(page - 1) * actualPageSize > int.MaxValue)
        {
            errorResult = ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Некорректные параметры пагинации",
                "Смещение страницы превышает допустимый диапазон.",
                ApiErrorCodes.ValidationFailed);
            return false;
        }

        errorResult = null;
        return true;
    }

    private static ProjectDto MapToProjectDto(Project project)
    {
        return new ProjectDto
        {
            Id = project.Id,
            Name = project.Name,
            RepoUrl = project.RepoUrl,
            OwnerId = project.OwnerId
        };
    }

    private static AnalysisSummaryDto MapToAnalysisSummaryDto(Analysis analysis)
    {
        return new AnalysisSummaryDto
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
        };
    }

    private static AnalysisDto MapToAnalysisDto(Analysis analysis)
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
            Results =
            [
                .. analysis.Results.Select(result => new AnalysisResultDto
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
                    AnalyzerType = result.AnalysisRule?.AnalyzerType
                        ?? throw new InvalidOperationException(
                            $"AnalysisResult {result.Id} has no associated AnalysisRule.")
                })
            ]
        };
    }
}
