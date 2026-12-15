using Microsoft.EntityFrameworkCore.Metadata;

namespace NetScope.Analyzers.DatabaseAnalyzer.Providers;

public interface IEfCoreModelInspector
{
    Task<IModel> InspectAsync(DatabaseProjectResolution resolution, CancellationToken cancellationToken = default);
}
