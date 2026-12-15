namespace NetScope.Backend.Domain.Entities;

public class Commit
{
    public int Id { get; set; }

    public int ProjectId { get; set; }

    public string CommitHash { get; set; } = null!;

    public DateTime CommitDate { get; set; }

    public string[] ParentHashes { get; set; } = [];

    public bool IsVerified { get; set; }

    public string? Message { get; set; }

    public string GitHubUrl { get; set; } = null!;

    public Project Project { get; set; } = null!;

    public ICollection<Analysis> Analyses { get; set; } = new List<Analysis>();
}
