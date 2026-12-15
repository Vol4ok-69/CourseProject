using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Domain.Entities;

public class AnalysisResult
{
    public int Id { get; set; }

    public int AnalysisId { get; set; }

    public int RuleId { get; set; }

    public string FilePath { get; set; } = null!;

    public int LineNumber { get; set; }

    public int? ColumnNumber { get; set; }

    public string? DiagnosticCode { get; set; }

    public string Rule { get; set; } = null!;

    public string Message { get; set; } = null!;

    public Severity Severity { get; set; }

    public string? Recommendation { get; set; }

    public Analysis Analysis { get; set; } = null!;

    public AnalysisRule AnalysisRule { get; set; } = null!;
}
