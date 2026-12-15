using NetScope.Backend.Application.Analyzers;
using NetScope.Analyzers.DatabaseAnalyzer.Metadata;

namespace NetScope.Analyzers.DatabaseAnalyzer.Providers;

public interface IDatabaseMetadataProvider
{
    Task<DatabaseMetadata> GetMetadataAsync(AnalyzerContext context, CancellationToken cancellationToken = default);
}
