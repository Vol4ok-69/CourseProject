using System.ComponentModel.DataAnnotations;

namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Запрос на захват пакета исходящих уведомлений Bot из очереди Outbox.
/// </summary>
public class ClaimBotNotificationsDto
{
    /// <summary>
    /// Максимальное количество уведомлений в запрашиваемом пакете (значения больше серверного лимита автоматически ограничиваются сервером).
    /// </summary>
    [Range(1, int.MaxValue, ErrorMessage = "Размер пакета (batchSize) должен быть больше 0.")]
    public int BatchSize { get; set; } = 20;
}
