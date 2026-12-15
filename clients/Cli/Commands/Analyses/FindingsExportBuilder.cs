using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetScope.Cli.Api.Contracts;

namespace NetScope.Cli.Commands.Analyses;

internal enum ExportGroupingMode
{
    Flat,
    ByFile,
    ByRule
}

internal sealed class FindingsExportOptions
{
    public ExportGroupingMode Grouping { get; init; } = ExportGroupingMode.Flat;
    public IReadOnlySet<Severity>? Severities { get; init; }
    public IReadOnlySet<AnalyzerType>? Analyzers { get; init; }
    public IReadOnlySet<string>? Rules { get; init; }
    public IReadOnlyList<string> ExcludedPathPatterns { get; init; } = [];
    public bool IncludeMetadata { get; init; } = true;
    public bool Compact { get; init; }
}

internal static class FindingsExportBuilder
{
    private static readonly JsonSerializerOptions IndentedJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly JsonSerializerOptions CompactJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static string BuildJson(AnalysisDto analysis, FindingsExportOptions options)
    {
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(options);

        var allFindings = analysis.Results?.ToList() ?? [];
        var normalizedExcludes = options.ExcludedPathPatterns
            .Select(NormalizePath)
            .Where(p => p.Length > 0)
            .ToList();

        var filtered = allFindings.Where(item => MatchesFilters(item, options, normalizedExcludes)).ToList();
        var exported = filtered.Select(ToExportedFinding).ToList();

        var summary = new Dictionary<string, int>(4, StringComparer.Ordinal)
        {
            ["Critical"] = 0,
            ["Error"] = 0,
            ["Warning"] = 0,
            ["Info"] = 0
        };

        foreach (var item in exported)
        {
            if (summary.TryGetValue(item.Severity, out var currentCount))
            {
                summary[item.Severity] = currentCount + 1;
            }
        }

        var selectedRules = (options.Rules is { Count: > 0 }
                ? options.Rules
                : allFindings.Select(f => f.Rule).Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r!))
            .Select(r => r.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(r => r, StringComparer.Ordinal)
            .ToList();

        var meta = options.IncludeMetadata
            ? new ExportMetadata(
                AnalysisId: analysis.Id ?? 0,
                Status: analysis.Status?.ToString(),
                CreatedAt: analysis.CreatedAt,
                CompletedAt: analysis.CompletedAt,
                ExportedAt: DateTimeOffset.UtcNow,
                TotalFindings: allFindings.Count,
                ExportedFindings: exported.Count,
                Summary: summary,
                SelectedRules: selectedRules)
            : null;

        object payload = options.Grouping switch
        {
            ExportGroupingMode.ByFile => new ByFileExportPayload(
                meta,
                BuildGroupedDictionary(exported, item => string.IsNullOrEmpty(item.FilePath) ? "(без файла)" : item.FilePath)),
            ExportGroupingMode.ByRule => new ByRuleExportPayload(
                meta,
                BuildGroupedDictionary(exported, item => item.Rule)),
            _ => new FlatExportPayload(meta, exported)
        };

        return JsonSerializer.Serialize(
            payload,
            options.Compact ? CompactJsonOptions : IndentedJsonOptions);
    }

    private static bool MatchesFilters(
        AnalysisResultDto item,
        FindingsExportOptions options,
        IReadOnlyList<string> normalizedExcludes)
    {
        if (options.Rules is { Count: > 0 } &&
            (string.IsNullOrWhiteSpace(item.Rule) || !options.Rules.Contains(item.Rule)))
        {
            return false;
        }

        if (options.Severities is { Count: > 0 } &&
            (!item.Severity.HasValue || !options.Severities.Contains(item.Severity.Value)))
        {
            return false;
        }

        if (options.Analyzers is { Count: > 0 } &&
            (!item.AnalyzerType.HasValue || !options.Analyzers.Contains(item.AnalyzerType.Value)))
        {
            return false;
        }

        if (normalizedExcludes.Count > 0)
        {
            var normalizedFile = NormalizePath(item.FilePath ?? string.Empty);
            foreach (var pattern in normalizedExcludes)
            {
                if (normalizedFile.Contains(pattern, StringComparison.Ordinal))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static string NormalizePath(string path) =>
        path.Trim().Replace('\\', '/').ToLowerInvariant();

    private static ExportedFinding ToExportedFinding(AnalysisResultDto item) =>
        new(
            Id: item.Id ?? 0,
            Rule: item.Rule ?? string.Empty,
            DiagnosticCode: item.DiagnosticCode,
            AnalyzerType: item.AnalyzerType?.ToString() ?? string.Empty,
            Severity: item.Severity?.ToString() ?? string.Empty,
            FilePath: item.FilePath ?? string.Empty,
            LineNumber: item.LineNumber ?? 0,
            ColumnNumber: item.ColumnNumber,
            Message: item.Message ?? string.Empty,
            Recommendation: item.Recommendation);

    private static SortedDictionary<string, List<ExportedFinding>> BuildGroupedDictionary(
        IEnumerable<ExportedFinding> items,
        Func<ExportedFinding, string> keySelector)
    {
        var grouped = new SortedDictionary<string, List<ExportedFinding>>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            var key = keySelector(item);
            if (!grouped.TryGetValue(key, out var bucket))
            {
                bucket = [];
                grouped[key] = bucket;
            }

            bucket.Add(item);
        }

        return grouped;
    }

    private sealed record ExportedFinding(
        [property: JsonPropertyName("id")] int Id,
        [property: JsonPropertyName("rule")] string Rule,
        [property: JsonPropertyName("diagnosticCode")] [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? DiagnosticCode,
        [property: JsonPropertyName("analyzerType")] string AnalyzerType,
        [property: JsonPropertyName("severity")] string Severity,
        [property: JsonPropertyName("filePath")] string FilePath,
        [property: JsonPropertyName("lineNumber")] int LineNumber,
        [property: JsonPropertyName("columnNumber")] [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? ColumnNumber,
        [property: JsonPropertyName("message")] string Message,
        [property: JsonPropertyName("recommendation")] [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Recommendation);

    private sealed record ExportMetadata(
        [property: JsonPropertyName("analysisId")] int AnalysisId,
        [property: JsonPropertyName("status")] [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Status,
        [property: JsonPropertyName("createdAt")] [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] DateTimeOffset? CreatedAt,
        [property: JsonPropertyName("completedAt")] [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] DateTimeOffset? CompletedAt,
        [property: JsonPropertyName("exportedAt")] DateTimeOffset ExportedAt,
        [property: JsonPropertyName("totalFindings")] int TotalFindings,
        [property: JsonPropertyName("exportedFindings")] int ExportedFindings,
        [property: JsonPropertyName("summary")] Dictionary<string, int> Summary,
        [property: JsonPropertyName("selectedRules")] IReadOnlyList<string> SelectedRules);

    private sealed record FlatExportPayload(
        [property: JsonPropertyName("meta")] ExportMetadata? Meta,
        [property: JsonPropertyName("findings")] IReadOnlyList<ExportedFinding> Findings);

    private sealed record ByFileExportPayload(
        [property: JsonPropertyName("meta")] ExportMetadata? Meta,
        [property: JsonPropertyName("files")] SortedDictionary<string, List<ExportedFinding>> Files);

    private sealed record ByRuleExportPayload(
        [property: JsonPropertyName("meta")] ExportMetadata? Meta,
        [property: JsonPropertyName("rules")] SortedDictionary<string, List<ExportedFinding>> Rules);
}
