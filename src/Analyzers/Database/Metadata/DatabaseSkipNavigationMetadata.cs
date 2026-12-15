namespace NetScope.Analyzers.DatabaseAnalyzer.Metadata;

public sealed class DatabaseSkipNavigationMetadata
{
    public string NavigationName { get; init; } = null!;

    public string TargetEntityName { get; init; } = null!;

    public string JoinEntityTableName { get; init; } = null!;

    public string? JoinEntityName { get; init; }

    public bool IsImplicitJoinEntity { get; init; }

    public string? InverseNavigationName { get; init; }

    public string? TargetEntityId { get; init; }

    public string? JoinEntityId { get; init; }

    public SourceLocation? Location { get; init; }
}
