using NetScope.Backend.Api.Authentication;
using NetScope.Backend.Api.Common;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Exceptions;
using NetScope.Backend.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;

namespace NetScope.Backend.Api.Controllers;

/// <summary>
/// Предоставляет служебные эндпоинты для надёжной доставки исходящих уведомлений Bot через PostgreSQL Outbox.
/// </summary>
/// <remarks>
/// Все операции требуют сервисной аутентификации <c>BotApiKey</c> (заголовок <c>X-NetScope-Bot-Key</c>)
/// и работают без заголовка <c>X-NetScope-Bot-User-Id</c>: получатель каждого уведомления определяется
/// на сервере исключительно по связанному <c>BotAccount</c>.
/// </remarks>
[ApiController]
[Authorize(Policy = BotApiKeyAuthenticationDefaults.BotPolicy)]
[EnableRateLimiting(RateLimitingPolicies.BotIntegrationPolicy)]
[Route("api/integrations/bot/notifications")]
[Produces("application/json")]
public class BotNotificationsController(BotOutboxService botOutboxService) : ControllerBase
{
    private const int DefaultClaimBatchSize = 20;

    /// <summary>
    /// Атомарно захватывает пачку готовых к отправке уведомлений из очереди Outbox с выдачей аренды (lease) и уникальных <c>ClaimToken</c>.
    /// </summary>
    /// <remarks>
    /// Захватываются уведомления в статусе <c>Pending</c> (с наступившим <c>NextAttemptAt</c>) или <c>Processing</c>
    /// с истекшей арендой (<c>LockedUntil</c>), относящиеся только к активным привязкам <c>BotAccount</c> со включёнными уведомлениями.
    /// Параллельные экземпляры обработчика не получают одно и то же уведомление одновременно за счёт <c>FOR UPDATE SKIP LOCKED</c>.
    /// </remarks>
    /// <param name="dto">Параметры запроса размера пакета (опционально).</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>Пакет захваченных уведомлений с реквизитами получателя и токенами аренды.</returns>
    [HttpPost("claim")]
    [ProducesResponseType(typeof(ClaimBotNotificationsResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ClaimBotNotificationsResponseDto>> Claim(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ClaimBotNotificationsDto? dto = null,
        CancellationToken cancellationToken = default)
    {
        var batchSize = dto?.BatchSize ?? DefaultClaimBatchSize;
        if (batchSize < 1)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Ошибка валидации",
                "Размер пакета (batchSize) должен быть больше 0.",
                ApiErrorCodes.ValidationFailed);
        }

        var response = await botOutboxService.ClaimBatchAsync(batchSize, cancellationToken);
        return Ok(response);
    }

    /// <summary>
    /// Подтверждает успешную доставку захваченного уведомления по его идентификатору и действующему <c>ClaimToken</c>.
    /// </summary>
    /// <param name="notificationId">Идентификатор уведомления в Outbox.</param>
    /// <param name="dto">Запрос, содержащий обязательный <c>ClaimToken</c>.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>204 No Content при успешном подтверждении доставки.</returns>
    [HttpPost("{notificationId:int}/ack")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Ack(
        int notificationId,
        [FromBody] AckBotNotificationDto dto,
        CancellationToken cancellationToken = default)
    {
        var validationError = ValidateNotificationOperationInputs(notificationId, dto.ClaimToken);
        if (validationError is not null)
        {
            return validationError;
        }

        try
        {
            await botOutboxService.AcknowledgeAsync(notificationId, dto.ClaimToken, cancellationToken);
            return NoContent();
        }
        catch (BotIntegrationException exception)
        {
            return MapOutboxException(exception);
        }
    }

    /// <summary>
    /// Фиксирует неудачную попытку доставки захваченного уведомления, назначает время следующей попытки на сервере
    /// или переводит запись в терминальный статус <c>Failed</c> при исчерпании лимита попыток.
    /// </summary>
    /// <param name="notificationId">Идентификатор уведомления в Outbox.</param>
    /// <param name="dto">Запрос с обязательным <c>ClaimToken</c> и опциональным текстом ошибки.</param>
    /// <param name="cancellationToken">Токен отмены операции.</param>
    /// <returns>204 No Content при успешной обработке.</returns>
    [HttpPost("{notificationId:int}/retry")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Retry(
        int notificationId,
        [FromBody] RetryBotNotificationDto dto,
        CancellationToken cancellationToken = default)
    {
        var validationError = ValidateNotificationOperationInputs(notificationId, dto.ClaimToken);
        if (validationError is not null)
        {
            return validationError;
        }

        try
        {
            await botOutboxService.RetryAsync(notificationId, dto.ClaimToken, dto.Error, cancellationToken);
            return NoContent();
        }
        catch (BotIntegrationException exception)
        {
            return MapOutboxException(exception);
        }
    }

    private ObjectResult? ValidateNotificationOperationInputs(int notificationId, Guid claimToken)
    {
        if (notificationId <= 0)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Ошибка валидации",
                "Идентификатор уведомления должен быть положительным числом.",
                ApiErrorCodes.ValidationFailed);
        }

        if (claimToken == Guid.Empty)
        {
            return ApiProblemDetails.Create(
                this,
                StatusCodes.Status400BadRequest,
                "Ошибка валидации",
                "Токен захвата (claimToken) не может быть пустым.",
                ApiErrorCodes.ValidationFailed);
        }

        return null;
    }

    private ObjectResult MapOutboxException(BotIntegrationException exception)
    {
        return exception.Kind switch
        {
            BotIntegrationErrorKind.BotNotificationNotFound => ApiProblemDetails.Create(
                this,
                StatusCodes.Status404NotFound,
                "Ресурс не найден",
                exception.Message,
                ApiErrorCodes.BotNotificationNotFound),

            BotIntegrationErrorKind.BotNotificationClaimConflict => ApiProblemDetails.Create(
                this,
                StatusCodes.Status409Conflict,
                "Конфликт данных",
                exception.Message,
                ApiErrorCodes.BotNotificationClaimConflict),

            _ => ApiProblemDetails.Create(
                this,
                StatusCodes.Status500InternalServerError,
                "Внутренняя ошибка сервера",
                "Произошла ошибка при обработке операции Bot Outbox.",
                ApiErrorCodes.InternalServerError)
        };
    }
}
