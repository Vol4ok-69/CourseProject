using Domain.Enums;

namespace Domain.Entities;

public class AnalyzerTypeLookup
{
    public AnalyzerType Id { get; set; }

    public string Code { get; set; } = null!;

    public string Name { get; set; } = null!;
}
