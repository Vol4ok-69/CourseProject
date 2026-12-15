using System.Text.Json;
using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Ответ с пакетом уведомлений, захваченных Bot-клиентом в обработку.
/// </summary>
public class ClaimBotNotificationsResponseDto
{
    /// <summary>
    /// Захваченные уведомления, готовые к отправке.
    /// </summary>
    public IReadOnlyList<ClaimedBotNotificationDto> Items { get; set; } = [];
}

/// <summary>
/// Данные одного захваченного уведомления для доставки внешним Bot-клиентом.
/// </summary>
public class ClaimedBotNotificationDto
{
    /// <summary>
    /// Идентификатор уведомления в Outbox.
    /// </summary>
    public int Id { get; set; }

    /// <summary>
    /// Тип события уведомления.
    /// </summary>
    public BotNotificationType NotificationType { get; set; }

    /// <summary>
    /// Уникальный токен владения арендой, необходимый для последующего ACK или Retry.
    /// </summary>
    public Guid ClaimToken { get; set; }

    /// <summary>
    /// Внешний идентификатор пользователя во внешней платформе Bot (из актуальной привязки).
    /// </summary>
    public long BotUserId { get; set; }

    /// <summary>
    /// Идентификатор чата во внешней платформе Bot (из актуальной привязки).
    /// </summary>
    public long BotChatId { get; set; }

    /// <summary>
    /// Содержимое уведомления в формате JSON.
    /// </summary>
    public JsonElement Payload { get; set; }

    /// <summary>
    /// Количество уже зафиксированных неудачных попыток доставки.
    /// </summary>
    public int Attempts { get; set; }

    /// <summary>
    /// Дата и время создания уведомления в UTC.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Дата и время истечения текущей аренды (lease) в UTC.
    /// </summary>
    public DateTime LockedUntil { get; set; }
}
