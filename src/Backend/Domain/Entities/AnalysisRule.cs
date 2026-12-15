using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Domain.Entities;

public class AnalysisRule
{
    public int Id { get; set; }

    public string Code { get; set; } = null!;

    public string Name { get; set; } = null!;

    public string? Description { get; set; }

    public AnalyzerType AnalyzerType { get; set; }

    public Severity DefaultSeverity { get; set; }

    public bool IsActive { get; set; } = true;

    public ICollection<AnalysisResult> Results { get; set; } = new List<AnalysisResult>();

    public ICollection<ProjectRuleSetting> ProjectSettings { get; set; } = new List<ProjectRuleSetting>();
}
