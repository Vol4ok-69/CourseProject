namespace NetScope.Backend.Domain.Entities;

/// <summary>
/// Одноразовый токен привязки аккаунта NetScope к Bot-клиенту (хранится в виде хеша).
/// </summary>
public class BotLinkToken
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public string TokenHash { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? ConsumedAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    public User User { get; set; } = null!;
}
