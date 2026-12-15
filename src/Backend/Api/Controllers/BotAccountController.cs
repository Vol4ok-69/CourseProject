using System.Security.Claims;
using NetScope.Backend.Api.Common;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Exceptions;
using NetScope.Backend.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace NetScope.Backend.Api.Controllers;

/// <summary>
/// Предоставляет пользовательские операции управления привязкой учётной записи NetScope к Bot-клиенту.
/// </summary>
[ApiController]
[Authorize]
[Route("api/auth/me/bot")]
[Produces("application/json")]
public class BotAccountController(BotIntegrationService botIntegrationService) : ControllerBase
{
    /// <summary>
    /// Создаёт новый одноразовый токен привязки Bot-аккаунта, отзывая предыдущие неиспользованные токены пользователя.
    /// </summary>
    /// <remarks>
    /// Открытый токен возвращается только один раз при создании. Если в конфигурации сервера задано имя Bot (<c>Bot:Username</c>),
    /// дополнительно формируется ссылка формата <c>https://t.me/&lt;BotUsername&gt;?start=&lt;token&gt;</c>; иначе поле <c>deepLink</c> равно <c>null</c>.
    /// </remarks>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Одноразовый токен, срок действия и deep link.</returns>
    [HttpPost("link-token")]
    [ProducesResponseType(typeof(BotLinkTokenResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BotLinkTokenResponseDto>> CreateLinkToken(CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
        {
            return Unauthorized();
        }

        try
        {
            var result = await botIntegrationService.CreateLinkTokenAsync(userId, cancellationToken);
            return StatusCode(StatusCodes.Status201Created, result);
        }
        catch (BotIntegrationException exception)
        {
            return MapBotIntegrationException(exception);
        }
    }

    /// <summary>
    /// Возвращает текущее состояние привязки Bot-аккаунта для авторизованного пользователя.
    /// </summary>
    /// <remarks>
    /// При отсутствии активной привязки возвращается <c>200 OK</c> со значением <c>isLinked: false</c>.
    /// </remarks>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Состояние привязки Bot-аккаунта.</returns>
    [HttpGet]
    [ProducesResponseType(typeof(BotAccountStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BotAccountStatusDto>> GetStatus(CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
        {
            return Unauthorized();
        }

        try
        {
            var status = await botIntegrationService.GetStatusAsync(userId, cancellationToken);
            return Ok(status);
        }
        catch (BotIntegrationException exception)
        {
            return MapBotIntegrationException(exception);
        }
    }

    /// <summary>
    /// Включает или отключает уведомления для привязанного Bot-аккаунта текущего пользователя.
    /// </summary>
    /// <param name="dto">Новое состояние уведомлений.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Обновлённое состояние привязки Bot-аккаунта.</returns>
    [HttpPut("notifications")]
    [ProducesResponseType(typeof(BotAccountStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BotAccountStatusDto>> UpdateNotifications(
        [FromBody] UpdateBotNotificationsDto dto,
        CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
        {
            return Unauthorized();
        }

        try
        {
            var status = await botIntegrationService.UpdateNotificationsAsync(userId, dto.IsEnabled, cancellationToken);
            return Ok(status);
        }
        catch (BotIntegrationException exception)
        {
            return MapBotIntegrationException(exception);
        }
    }

    /// <summary>
    /// Отвязывает Bot-аккаунт от учётной записи текущего пользователя, отзывает активные токены и отменяет ожидающие уведомления.
    /// </summary>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>204 No Content при успешной отвязке.</returns>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Unlink(CancellationToken cancellationToken)
    {
        if (!TryGetCurrentUserId(out var userId))
        {
            return Unauthorized();
        }

        try
        {
            await botIntegrationService.UnlinkAsync(userId, cancellationToken);
            return NoContent();
        }
        catch (BotIntegrationException exception)
        {
            return MapBotIntegrationException(exception);
        }
    }

    private bool TryGetCurrentUserId(out int userId)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(userIdClaim, out userId);
    }

    private ObjectResult MapBotIntegrationException(BotIntegrationException exception)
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

            BotIntegrationErrorKind.InvalidLinkToken => ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Некорректный запрос",
                exception.Message,
                ApiErrorCodes.InvalidBotLinkToken),

            BotIntegrationErrorKind.LinkTokenExpired => ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт данных",
                exception.Message,
                ApiErrorCodes.BotLinkTokenExpired),

            BotIntegrationErrorKind.LinkTokenAlreadyUsed => ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт данных",
                exception.Message,
                ApiErrorCodes.BotLinkTokenAlreadyUsed),

            BotIntegrationErrorKind.LinkTokenRevoked => ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт данных",
                exception.Message,
                ApiErrorCodes.BotLinkTokenRevoked),

            BotIntegrationErrorKind.UserAlreadyLinked => ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт данных",
                exception.Message,
                ApiErrorCodes.BotAccountAlreadyLinked),

            BotIntegrationErrorKind.BotUserAlreadyLinked => ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт данных",
                exception.Message,
                ApiErrorCodes.BotUserAlreadyLinked),

            _ => ApiProblemDetails.Create(
                this,
                StatusCodes.Status500InternalServerError,
                "Внутренняя ошибка сервера",
                "Произошла ошибка при обработке операции интеграции Bot.",
                ApiErrorCodes.InternalServerError)
        };
    }
}
