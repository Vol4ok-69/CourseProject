using NetScope.Backend.Application.Analyzers;
using NetScope.Analyzers.DatabaseAnalyzer.Mapping;
using NetScope.Analyzers.DatabaseAnalyzer.Metadata;

namespace NetScope.Analyzers.DatabaseAnalyzer.Providers;

/// <summary>
/// Legacy/test-only: провайдер метаданных EF Core через сборку проекта.
/// Не регистрируется в production DI согласно ADR-001; сохранён для регрессионных тестов в <c>DatabaseAnalyzer.Tests</c>.
/// </summary>
public sealed class EfCoreMetadataProvider(
    IDatabaseProjectResolver projectResolver,
    IEfCoreModelInspector modelInspector,
    EfCoreMetadataMapper mapper
) : IDatabaseMetadataProvider
{
    public async Task<DatabaseMetadata> GetMetadataAsync(
        AnalyzerContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var resolution = await projectResolver.ResolveAsync(
            context,
            cancellationToken);

        if (resolution is null)
        {
            return new DatabaseMetadata();
        }

        var model = await modelInspector.InspectAsync(
            resolution,
            cancellationToken);

        return mapper.Map(model);
    }
}
