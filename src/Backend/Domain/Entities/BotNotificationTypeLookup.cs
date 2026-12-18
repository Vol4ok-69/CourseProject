using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Domain.Entities;

/// <summary>
/// Справочник типов уведомлений бота для целостности схемы PostgreSQL.
/// </summary>
public class BotNotificationTypeLookup
{
    public BotNotificationType Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}
