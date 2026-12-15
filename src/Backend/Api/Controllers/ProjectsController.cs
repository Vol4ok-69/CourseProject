using NetScope.Backend.Api.Common;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Exceptions;
using NetScope.Backend.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace NetScope.Backend.Api.Controllers;

/// <summary>
/// Предоставляет операции для работы с проектами.
/// </summary>
[Authorize]
[ApiController]
[Route("api/projects")]
[Produces("application/json")]
public class ProjectsController(ProjectService projectService, GitHubSyncService gitHubSyncService) : ControllerBase
{
    /// <summary>
    /// Получает постраничный список проектов текущего пользователя или всех проектов (для администратора).
    /// </summary>
    /// <param name="all">Признак запроса всех проектов (учитывается только для роли Admin).</param>
    /// <param name="page">Номер страницы (начиная с 1).</param>
    /// <param name="pageSize">Размер страницы (от 1 до 100).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Постраничный список проектов.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResultDto<ProjectDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PagedResultDto<ProjectDto>>> GetAll(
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

        var actualPageSize = Math.Min(pageSize, 100);
        if ((long)(page - 1) * actualPageSize > int.MaxValue)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Некорректные параметры пагинации",
                "Смещение страницы превышает допустимый диапазон.",
                ApiErrorCodes.ValidationFailed);
        }
        var isAdmin = User.IsInRole("Admin");

        var (projects, totalCount) = (isAdmin && all)
            ? await projectService.GetAllAsync(page, actualPageSize, cancellationToken)
            : await projectService.GetByOwnerIdAsync(userId, page, actualPageSize, cancellationToken);

        var projectDtos = projects.Select
        (
            project => new ProjectDto
            {
                Id = project.Id,
                Name = project.Name,
                RepoUrl = project.RepoUrl,
                OwnerId = project.OwnerId
            }
        ).ToList();

        return Ok(new PagedResultDto<ProjectDto>(projectDtos, totalCount, page, actualPageSize));
    }

    /// <summary>
    /// Получает проект по его идентификатору.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Данные проекта.</returns>
    [HttpGet("{projectSelector}")]
    [ProducesResponseType(typeof(ProjectDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectDto>> GetById(string projectSelector, CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var isAdmin = User.IsInRole("Admin");
        var resolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
        if (!resolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, resolution);
        }

        var project = resolution.Value!;

        var projectDto = new ProjectDto
        {
            Id = project.Id,
            Name = project.Name,
            RepoUrl = project.RepoUrl,
            OwnerId = project.OwnerId
        };

        return Ok(projectDto);
    }

    /// <summary>
    /// Получает постраничный список проектов указанного владельца.
    /// </summary>
    /// <param name="ownerId">Идентификатор владельца проектов.</param>
    /// <param name="page">Номер страницы (начиная с 1).</param>
    /// <param name="pageSize">Размер страницы (от 1 до 100).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Постраничный список проектов владельца.</returns>
    [HttpGet("owner/{ownerId:int}")]
    [ProducesResponseType(typeof(PagedResultDto<ProjectDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResultDto<ProjectDto>>> GetByOwnerId(
        int ownerId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var isAdmin = User.IsInRole("Admin");

        if (ownerId != userId && !isAdmin)
        {
            return Forbid();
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

        var actualPageSize = Math.Min(pageSize, 100);
        if ((long)(page - 1) * actualPageSize > int.MaxValue)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Некорректные параметры пагинации",
                "Смещение страницы превышает допустимый диапазон.",
                ApiErrorCodes.ValidationFailed);
        }
        var (projects, totalCount) = await projectService.GetByOwnerIdAsync(ownerId, page, actualPageSize, cancellationToken);

        var projectDtos = projects.Select
        (
            project => new ProjectDto
            {
                Id = project.Id,
                Name = project.Name,
                RepoUrl = project.RepoUrl,
                OwnerId = project.OwnerId
            }
        ).ToList();

        return Ok(new PagedResultDto<ProjectDto>(projectDtos, totalCount, page, actualPageSize));
    }

    /// <summary>
    /// Создает новый проект.
    /// </summary>
    /// <param name="dto">Данные создаваемого проекта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Созданный проект.</returns>
    [HttpPost]
    [ProducesResponseType(typeof(ProjectDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectDto>> Create(CreateProjectDto dto, CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        try
        {
            var project = await projectService.CreateAsync(dto, userId, cancellationToken);

            var projectDto = new ProjectDto
            {
                Id = project.Id,
                Name = project.Name,
                RepoUrl = project.RepoUrl,
                OwnerId = project.OwnerId
            };

            return CreatedAtAction(nameof(GetById), new { projectSelector = project.Id }, projectDto);
        }
        catch (InvalidOperationException exception)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт данных",
                exception.Message,
                ApiErrorCodes.ProjectNameDuplicate);
        }
        catch (DbUpdateException exception) when (IsProjectUniqueConstraintViolation(exception))
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт данных",
                "Проект с таким именем уже существует.",
                ApiErrorCodes.ProjectNameDuplicate);
        }
    }

    /// <summary>
    /// Обновляет данные проекта.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="dto">Новые данные проекта.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Обновленный проект.</returns>
    [HttpPut("{projectSelector}")]
    [ProducesResponseType(typeof(ProjectDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectDto>> Update(string projectSelector, UpdateProjectDto dto, CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var isAdmin = User.IsInRole("Admin");
        var resolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
        if (!resolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, resolution);
        }

        var project = resolution.Value!;

        try
        {
            var updatedProject = await projectService.UpdateAsync(project.Id, dto, cancellationToken);

            if (updatedProject is null)
            {
                return NotFound();
            }

            var projectDto = new ProjectDto
            {
                Id = updatedProject.Id,
                Name = updatedProject.Name,
                RepoUrl = updatedProject.RepoUrl,
                OwnerId = updatedProject.OwnerId
            };

            return Ok(projectDto);
        }
        catch (InvalidOperationException exception)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт данных",
                exception.Message,
                ApiErrorCodes.ProjectNameDuplicate);
        }
        catch (DbUpdateException exception) when (IsProjectUniqueConstraintViolation(exception))
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт данных",
                "Проект с таким именем уже существует.",
                ApiErrorCodes.ProjectNameDuplicate);
        }
    }

    /// <summary>
    /// Удаляет проект.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    [HttpDelete("{projectSelector}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(string projectSelector, CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var isAdmin = User.IsInRole("Admin");
        var resolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
        if (!resolution.IsSuccess)
        {
            return ApiProblemDetails.FromResolution(this, resolution);
        }

        var project = resolution.Value!;

        var deleted = await projectService.DeleteAsync(project.Id, cancellationToken);

        if (!deleted)
        {
            return NotFound();
        }

        return NoContent();
    }

    /// <summary>
    /// Синхронизирует проект с GitHub.
    /// </summary>
    /// <param name="projectSelector">Селектор проекта (числовой ID или имя проекта).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Результат синхронизации.</returns>
    [HttpPost("{projectSelector}/github/sync")]
    [ProducesResponseType(typeof(GitHubSyncResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    public async Task<ActionResult<GitHubSyncResultDto>> SyncGitHub(string projectSelector, CancellationToken cancellationToken)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);

        if (userIdClaim is null || !int.TryParse(userIdClaim, out var userId))
        {
            return Unauthorized();
        }

        var isAdmin = User.IsInRole("Admin");
        var resolution = await projectService.ResolveProjectAsync(projectSelector, userId, isAdmin, cancellationToken);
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

    private static bool IsProjectUniqueConstraintViolation(DbUpdateException exception)
    {
        if (exception.InnerException is Npgsql.PostgresException postgresException)
        {
            return postgresException.SqlState == "23505" &&
                   (postgresException.ConstraintName == "IX_Projects_OwnerId_Name" ||
                    postgresException.ConstraintName?.Contains("Projects_OwnerId_Name", StringComparison.OrdinalIgnoreCase) == true);
        }

        var inner = exception.InnerException;
        if (inner != null && inner.GetType().Name == "SqliteException")
        {
            return inner.Message.Contains("Projects.OwnerId", StringComparison.OrdinalIgnoreCase) ||
                   inner.Message.Contains("Projects.Name", StringComparison.OrdinalIgnoreCase) ||
                   inner.Message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }
}
