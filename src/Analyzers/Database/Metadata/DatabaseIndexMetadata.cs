namespace NetScope.Analyzers.DatabaseAnalyzer.Metadata;

public sealed class DatabaseIndexMetadata
{
    public string Name { get; init; } = null!;

    public IReadOnlyList<string> PropertyNames { get; init; } = [];

    public bool IsUnique { get; init; }

    public string? Filter { get; init; }

    public bool IsExplicitName { get; init; }

    public SourceLocation? Location { get; init; }
}
