using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Domain.Entities;

/// <summary>
/// Запись исходящей очереди уведомлений для доставки внешним Bot-клиентом.
/// </summary>
public class BotNotification
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public int? BotAccountId { get; set; }

    public BotNotificationType NotificationType { get; set; }

    public string Payload { get; set; } = null!;

    public BotNotificationStatus Status { get; set; }

    public int Attempts { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime NextAttemptAt { get; set; }

    public DateTime? LockedUntil { get; set; }

    public Guid? ClaimToken { get; set; }

    public DateTime? SentAt { get; set; }

    public string? LastError { get; set; }

    public User User { get; set; } = null!;

    public BotAccount? BotAccount { get; set; }
}
