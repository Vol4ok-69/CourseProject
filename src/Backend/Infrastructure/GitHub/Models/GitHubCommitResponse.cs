namespace NetScope.Backend.Infrastructure.GitHub.Models;

public class GitHubCommitResponse
{
    public string Sha { get; set; } = null!;
    public string? HtmlUrl { get; set; }
    public GitHubCommitDetails? Commit { get; set; }
    public List<GitHubCommitParentResponse>? Parents { get; set; }
}

public class GitHubCommitDetails
{
    public string? Message { get; set; }

    public GitHubCommitAuthor? Author { get; set; }
}

public class GitHubCommitAuthor
{
    public DateTime? Date { get; set; }
}

public class GitHubCommitParentResponse
{
    public string Sha { get; set; } = null!;
}
