namespace NetScope.Backend.Domain.Entities;

public class User
{
    public int Id { get; set; }

    public string Username { get; set; } = null!;

    public string PasswordHash { get; set; } = null!;

    public int RoleId { get; set; }

    public Role Role { get; set; } = null!;

    public ICollection<Project> Projects { get; set; } = new List<Project>();

    public BotAccount? BotAccount { get; set; }

    public ICollection<BotLinkToken> BotLinkTokens { get; set; } = new List<BotLinkToken>();

    public ICollection<BotNotification> BotNotifications { get; set; } = new List<BotNotification>();

    public string? EncryptedGitHubToken { get; set; }

    public string? GitHubUsername { get; set; }

    public DateTime? GitHubTokenCreatedAt { get; set; }
}
