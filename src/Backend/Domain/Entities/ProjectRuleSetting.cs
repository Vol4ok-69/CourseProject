using Domain.Enums;

namespace Domain.Entities;

public class ProjectRuleSetting
{
    public int ProjectId { get; set; }

    public int RuleId { get; set; }

    public bool IsEnabled { get; set; } = true;

    public Severity? SeverityOverride { get; set; }

    public string? Configuration { get; set; }

    public Project Project { get; set; } = null!;

    public AnalysisRule Rule { get; set; } = null!;
}
