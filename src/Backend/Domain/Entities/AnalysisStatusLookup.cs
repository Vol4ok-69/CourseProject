using Domain.Enums;

namespace Domain.Entities;

public class AnalysisStatusLookup
{
    public AnalysisStatus Id { get; set; }

    public string Code { get; set; } = null!;

    public string Name { get; set; } = null!;
}
