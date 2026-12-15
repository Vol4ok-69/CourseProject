namespace NetScope.Backend.Domain.Entities;

/// <summary>
/// Привязка учётной записи пользователя NetScope к аккаунту внешнего Bot-клиента.
/// </summary>
public class BotAccount
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public long BotUserId { get; set; }

    public long BotChatId { get; set; }

    public string? BotUsername { get; set; }

    public bool IsNotificationsEnabled { get; set; } = true;

    public DateTime LinkedAt { get; set; }

    public DateTime? LastInteractionAt { get; set; }

    public User User { get; set; } = null!;

    public ICollection<BotNotification> Notifications { get; set; } = new List<BotNotification>();
}
