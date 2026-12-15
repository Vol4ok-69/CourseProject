namespace NetScope.Backend.Application.DTOs;

/// <summary>
/// Состояние привязки учётной записи NetScope к Bot-аккаунту.
/// </summary>
public class BotAccountStatusDto
{
    /// <summary>
    /// Признак наличия активной привязки Bot-аккаунта.
    /// </summary>
    public bool IsLinked { get; set; }

    /// <summary>
    /// Имя пользователя во внешней платформе Bot, если оно доступно.
    /// </summary>
    public string? BotUsername { get; set; }

    /// <summary>
    /// Признак включённых уведомлений для привязки.
    /// </summary>
    public bool IsNotificationsEnabled { get; set; }

    /// <summary>
    /// Дата и время создания привязки в формате UTC, если привязка активна.
    /// </summary>
    public DateTime? LinkedAt { get; set; }
}
