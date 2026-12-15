namespace NetScope.Backend.Domain.Enums;

/// <summary>
/// Состояние доставки уведомления в очереди BotNotificationOutbox.
/// </summary>
public enum BotNotificationStatus
{
    Pending,
    Processing,
    Sent,
    Failed,
    Cancelled
}
