using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Запрос на фиксацию неудачной доставки уведомления и постановку на повторную попытку (либо перевод в Failed).
/// </summary>
public class RetryBotNotificationDto
{
    /// <summary>
    /// Уникальный токен владения арендой, полученный при захвате уведомления.
    /// </summary>
    [Required(ErrorMessage = "Необходимо указать токен захвата (claimToken).")]
    [JsonRequired]
    public required Guid ClaimToken { get; set; }

    /// <summary>
    /// Ограниченное техническое описание причины неудачной доставки (без секретов и лишних персональных данных).
    /// </summary>
    [StringLength(500, ErrorMessage = "Описание ошибки не должно превышать 500 символов.")]
    public string? Error { get; set; }
}
