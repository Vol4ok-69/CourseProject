using NetScope.Backend.Application.Analyzers;
using NetScope.Analyzers.DatabaseAnalyzer.Roslyn;

namespace NetScope.Analyzers.DatabaseAnalyzer.Runner;

public sealed class ContainerAnalysisResult
{
    public string Status { get; init; } = "Success"; // "Success", "PartialSuccess", "Failed", "Unavailable", "TimedOut", "Cancelled"

    public IReadOnlyList<AnalyzerFinding> Findings { get; init; } = [];

    public IReadOnlyList<string> Diagnostics { get; init; } = [];

    public string? ErrorMessage { get; init; }
}

public interface IDatabaseContainerRunner
{
    Task<ContainerAnalysisResult> RunAnalysisAsync(
        RoslynModelExtractionResult extraction,
        int analysisId,
        Guid executionToken,
        NetScope.Backend.Application.Interfaces.IAnalysisLeaseGuard leaseGuard,
        CancellationToken cancellationToken = default);

    Task<ContainerAnalysisResult> RunAnalysisAsync(
        RoslynModelExtractionResult extraction,
        int analysisId,
        Guid executionToken,
        NetScope.Backend.Application.Interfaces.IAnalysisLeaseGuard leaseGuard,
        IReadOnlyList<string>? enabledRules,
        IReadOnlyDictionary<string, System.Text.Json.JsonElement>? ruleConfigurations,
        CancellationToken cancellationToken = default) =>
        RunAnalysisAsync(extraction, analysisId, executionToken, leaseGuard, cancellationToken);

    Task<ContainerAnalysisResult> RunAnalysisAsync(
        RoslynModelExtractionResult extraction,
        int analysisId,
        Guid executionToken,
        CancellationToken cancellationToken = default);
}
