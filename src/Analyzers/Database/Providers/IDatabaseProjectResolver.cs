using NetScope.Backend.Application.Analyzers;

namespace NetScope.Analyzers.DatabaseAnalyzer.Providers;

public interface IDatabaseProjectResolver
{
    Task<DatabaseProjectResolution?> ResolveAsync(
        AnalyzerContext context,
        CancellationToken cancellationToken = default);
}
