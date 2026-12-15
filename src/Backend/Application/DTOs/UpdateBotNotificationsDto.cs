using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Запрос на включение или отключение уведомлений для привязанного Bot-аккаунта.
/// </summary>
public class UpdateBotNotificationsDto
{
    /// <summary>
    /// Требуемое состояние доставки уведомлений.
    /// </summary>
    [Required(ErrorMessage = "Необходимо указать состояние уведомлений.")]
    [JsonRequired]
    public required bool IsEnabled { get; set; }
}
