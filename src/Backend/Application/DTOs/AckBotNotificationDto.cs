using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Запрос на подтверждение успешной доставки захваченного уведомления Bot.
/// </summary>
public class AckBotNotificationDto
{
    /// <summary>
    /// Уникальный токен владения арендой, полученный при захвате уведомления.
    /// </summary>
    [Required(ErrorMessage = "Необходимо указать токен захвата (claimToken).")]
    [JsonRequired]
    public required Guid ClaimToken { get; set; }
}
