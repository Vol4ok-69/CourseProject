using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Запрос на погашение одноразового токена привязки и связывание учётной записи NetScope с Bot-аккаунтом.
/// </summary>
public class RedeemBotLinkTokenDto
{
    /// <summary>
    /// Одноразовый открытый токен привязки, полученный из команды <c>/start &lt;token&gt;</c>.
    /// </summary>
    [Required(ErrorMessage = "Токен привязки обязателен.")]
    [MinLength(1, ErrorMessage = "Токен привязки не может быть пустым.")]
    public string Token { get; set; } = null!;

    /// <summary>
    /// Внешний идентификатор пользователя в Telegram.
    /// </summary>
    [Required(ErrorMessage = "Необходимо указать идентификатор пользователя Bot.")]
    [JsonRequired]
    [Range(1, long.MaxValue, ErrorMessage = "Идентификатор пользователя Bot должен быть положительным числом.")]
    public required long BotUserId { get; set; }

    /// <summary>
    /// Идентификатор чата для доставки уведомлений.
    /// </summary>
    [Required(ErrorMessage = "Необходимо указать идентификатор чата Bot.")]
    [JsonRequired]
    public required long BotChatId { get; set; }

    /// <summary>
    /// Публичное имя пользователя во внешней платформе (опционально).
    /// </summary>
    [StringLength(255, ErrorMessage = "Имя пользователя Bot не должно превышать 255 символов.")]
    public string? BotUsername { get; set; }
}
