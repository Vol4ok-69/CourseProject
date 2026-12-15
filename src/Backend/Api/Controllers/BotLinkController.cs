using System.Globalization;
using NetScope.Backend.Api.Authentication;
using NetScope.Backend.Api.Common;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Exceptions;
using NetScope.Backend.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace NetScope.Backend.Api.Controllers;

/// <summary>
/// Предоставляет служебные операции привязки и отвязки Bot-аккаунта.
/// </summary>
[ApiController]
[Authorize(Policy = BotApiKeyAuthenticationDefaults.BotPolicy)]
[EnableRateLimiting(RateLimitingPolicies.BotIntegrationPolicy)]
[Route("api/integrations/bot/link")]
[Produces("application/json")]
public class BotLinkController(BotIntegrationService botIntegrationService) : ControllerBase
{
    /// <summary>
    /// Атомарно погашает одноразовый токен привязки и создаёт активную связь пользователя NetScope с Bot-аккаунтом.
    /// </summary>
    /// <param name="dto">Токен привязки и идентификаторы внешнего Bot-пользователя и чата.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Состояние созданной или идемпотентно подтверждённой привязки.</returns>
    [HttpPost]
    [ProducesResponseType(typeof(BotAccountStatusDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<BotAccountStatusDto>> Redeem(
        [FromBody] RedeemBotLinkTokenDto dto,
        CancellationToken cancellationToken = default)
    {
        if (dto.BotChatId == 0)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Ошибка валидации",
                "Идентификатор чата Bot не может быть равен нулю.",
                ApiErrorCodes.ValidationFailed);
        }

        try
        {
            var status = await botIntegrationService.RedeemLinkTokenAsync(
                dto.Token,
                dto.BotUserId,
                dto.BotChatId,
                dto.BotUsername,
                cancellationToken);

            return Ok(status);
        }
        catch (BotIntegrationException exception)
        {
            return MapBotIntegrationException(exception);
        }
    }

    /// <summary>
    /// Выполняет отвязку Bot-аккаунта по заголовку <c>X-NetScope-Bot-User-Id</c>,
    /// отзывает активные токены и отменяет ожидающие уведомления.
    /// </summary>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    [HttpDelete]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Unlink(CancellationToken cancellationToken = default)
    {
        if (!Request.Headers.TryGetValue(BotApiKeyAuthenticationDefaults.BotUserIdHeaderName, out var headerValues)
            || headerValues.Count != 1
            || string.IsNullOrWhiteSpace(headerValues[0]))
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Некорректный запрос",
                $"Обязательный заголовок '{BotApiKeyAuthenticationDefaults.BotUserIdHeaderName}' отсутствует или задан некорректно.",
                ApiErrorCodes.ValidationFailed);
        }

        var rawBotUserId = headerValues[0]!.Trim();

        if (!long.TryParse(rawBotUserId, NumberStyles.None, CultureInfo.InvariantCulture, out var botUserId)
            || botUserId <= 0)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Некорректный запрос",
                $"Заголовок '{BotApiKeyAuthenticationDefaults.BotUserIdHeaderName}' должен содержать положительное целое число.",
                ApiErrorCodes.ValidationFailed);
        }

        try
        {
            await botIntegrationService.UnlinkByBotUserIdAsync(botUserId, cancellationToken);
            return NoContent();
        }
        catch (BotIntegrationException exception)
        {
            return MapBotIntegrationException(exception);
        }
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
                "Произошла ошибка при погашении токена привязки Bot.",
                ApiErrorCodes.InternalServerError)
        };
    }
}
