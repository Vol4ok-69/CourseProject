using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetScope.Bot.Api.Contracts;

namespace NetScope.Bot.Commands;

/// <summary>
/// Формирует отчёты по результатам анализа в форматах Markdown (<c>.md</c>) и JSON (<c>.json</c>)
/// для отправки файлом в Telegram.
/// </summary>
public static class BotReportExporter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true
    };

    public static byte[] BuildMarkdown(int projectId, AnalysisDto analysis)
    {
        ArgumentNullException.ThrowIfNull(analysis);

        var results = analysis.Results?.ToList() ?? [];
        var critical = results.Count(r => r.Severity == Severity.Critical);
        var error = results.Count(r => r.Severity == Severity.Error);
        var warning = results.Count(r => r.Severity == Severity.Warning);
        var info = results.Count(r => r.Severity == Severity.Info);

        var sb = new StringBuilder();
        sb.AppendLine($"# Отчёт анализа NetScope #{analysis.Id}");
        sb.AppendLine();
        sb.AppendLine($"- **Проект:** #{projectId}");
        sb.AppendLine($"- **Коммит ID:** {analysis.CommitId}");
        sb.AppendLine($"- **Статус:** {analysis.Status}");
        if (analysis.CreatedAt.HasValue)
        {
            sb.AppendLine($"- **Создан:** {analysis.CreatedAt.Value.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)}");
        }
        if (analysis.CompletedAt.HasValue)
        {
            sb.AppendLine($"- **Завершён:** {analysis.CompletedAt.Value.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)}");
        }

        sb.AppendLine();
        sb.AppendLine("## Сводка критичности");
        sb.AppendLine();
        sb.AppendLine($"- Всего замечаний: **{results.Count}**");
        sb.AppendLine($"- Critical: **{critical}**");
        sb.AppendLine($"- Error: **{error}**");
        sb.AppendLine($"- Warning: **{warning}**");
        sb.AppendLine($"- Info: **{info}**");

        if (results.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Замечания по файлам");

            var grouped = results
                .GroupBy(r => string.IsNullOrWhiteSpace(r.FilePath) ? "(без файла)" : r.FilePath)
                .OrderBy(g => g.Key, StringComparer.Ordinal);

            foreach (var group in grouped)
            {
                sb.AppendLine();
                sb.AppendLine($"### `{group.Key}`");
                sb.AppendLine();

                foreach (var item in group.OrderBy(f => f.LineNumber ?? 0).ThenBy(f => f.Id ?? 0))
                {
                    var location = item.ColumnNumber.HasValue
                        ? $"строка {item.LineNumber ?? 0}, столбец {item.ColumnNumber.Value}"
                        : $"строка {item.LineNumber ?? 0}";
                    var diag = string.IsNullOrWhiteSpace(item.DiagnosticCode) ? string.Empty : $" ({item.DiagnosticCode})";

                    sb.AppendLine($"- **[{item.Severity}] `{item.Rule}`{diag}** — {location}");
                    sb.AppendLine($"  - {item.Message}");
                    if (!string.IsNullOrWhiteSpace(item.Recommendation))
                    {
                        sb.AppendLine($"  - _Рекомендация:_ {item.Recommendation}");
                    }
                }
            }
        }

        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(sb.ToString());
    }

    public static byte[] BuildJson(AnalysisDto analysis)
    {
        ArgumentNullException.ThrowIfNull(analysis);

        var results = analysis.Results?.ToList() ?? [];
        var exported = results.Select(item => new ExportedFinding(
            Id: item.Id ?? 0,
            Rule: item.Rule ?? string.Empty,
            DiagnosticCode: item.DiagnosticCode,
            AnalyzerType: item.AnalyzerType?.ToString() ?? string.Empty,
            Severity: item.Severity?.ToString() ?? string.Empty,
            FilePath: item.FilePath ?? string.Empty,
            LineNumber: item.LineNumber ?? 0,
            ColumnNumber: item.ColumnNumber,
            Message: item.Message ?? string.Empty,
            Recommendation: item.Recommendation)).ToList();

        var summary = new Dictionary<string, int>(4, StringComparer.Ordinal)
        {
            ["Critical"] = results.Count(r => r.Severity == Severity.Critical),
            ["Error"] = results.Count(r => r.Severity == Severity.Error),
            ["Warning"] = results.Count(r => r.Severity == Severity.Warning),
            ["Info"] = results.Count(r => r.Severity == Severity.Info)
        };

        var selectedRules = results
            .Select(r => r.Rule)
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Select(r => r!.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(r => r, StringComparer.Ordinal)
            .ToList();

        var meta = new ExportMetadata(
            AnalysisId: analysis.Id ?? 0,
            Status: analysis.Status?.ToString(),
            CreatedAt: analysis.CreatedAt,
            CompletedAt: analysis.CompletedAt,
            ExportedAt: DateTimeOffset.UtcNow,
            TotalFindings: results.Count,
            ExportedFindings: exported.Count,
            Summary: summary,
            SelectedRules: selectedRules);

        var payload = new FlatExportPayload(meta, exported);
        var json = JsonSerializer.Serialize(payload, JsonOptions);
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(json);
    }

    public static byte[] BuildComparisonMarkdown(int projectId, AnalysisComparisonDto comparison)
    {
        ArgumentNullException.ThrowIfNull(comparison);

        var baseEp = comparison.BaseAnalysis;
        var targetEp = comparison.TargetAnalysis;
        var summary = comparison.Summary;
        var delta = summary?.NetDelta ?? 0;
        var deltaText = delta > 0 ? $"+{delta}" : delta.ToString(CultureInfo.InvariantCulture);

        var sb = new StringBuilder();
        sb.AppendLine($"# Сравнение анализов NetScope: #{baseEp?.Id} → #{targetEp?.Id}");
        sb.AppendLine();
        sb.AppendLine($"- **Проект:** #{projectId}");
        sb.AppendLine($"- **Базовый анализ:** #{baseEp?.Id} (commit `{baseEp?.CommitHash}`, замечаний: {baseEp?.FindingsCount ?? 0})");
        sb.AppendLine($"- **Целевой анализ:** #{targetEp?.Id} (commit `{targetEp?.CommitHash}`, замечаний: {targetEp?.FindingsCount ?? 0})");
        sb.AppendLine();
        sb.AppendLine("## Сводка изменений");
        sb.AppendLine();
        sb.AppendLine($"- Новых: **+{summary?.AddedCount ?? 0}** (Critical: {summary?.AddedBySeverity?.Critical ?? 0}, Error: {summary?.AddedBySeverity?.Error ?? 0}, Warning: {summary?.AddedBySeverity?.Warning ?? 0}, Info: {summary?.AddedBySeverity?.Info ?? 0})");
        sb.AppendLine($"- Исправленных: **-{summary?.ResolvedCount ?? 0}** (Critical: {summary?.ResolvedBySeverity?.Critical ?? 0}, Error: {summary?.ResolvedBySeverity?.Error ?? 0}, Warning: {summary?.ResolvedBySeverity?.Warning ?? 0}, Info: {summary?.ResolvedBySeverity?.Info ?? 0})");
        sb.AppendLine($"- Оставшихся: **={summary?.UnchangedCount ?? 0}**");
        sb.AppendLine($"- Чистая дельта: **{deltaText}**");

        AppendComparisonSection(sb, "Новые замечания", comparison.Added);
        AppendComparisonSection(sb, "Исправленные замечания", comparison.Resolved);
        AppendComparisonSection(sb, "Оставшиеся замечания", comparison.Unchanged);

        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(sb.ToString());
    }

    public static byte[] BuildComparisonJson(AnalysisComparisonDto comparison)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        var json = JsonSerializer.Serialize(comparison, JsonOptions);
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(json);
    }

    private static void AppendComparisonSection(StringBuilder sb, string title, ICollection<AnalysisResultDto>? items)
    {
        if (items is null || items.Count == 0)
        {
            return;
        }

        sb.AppendLine();
        sb.AppendLine($"## {title} ({items.Count})");
        sb.AppendLine();

        foreach (var item in items)
        {
            var diag = string.IsNullOrWhiteSpace(item.DiagnosticCode) ? string.Empty : $" ({item.DiagnosticCode})";
            sb.AppendLine($"- **[{item.Severity}] `{item.Rule}`{diag}** — `{item.FilePath}:{item.LineNumber ?? 0}`");
            sb.AppendLine($"  - {item.Message}");
        }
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
        [property: JsonPropertyName("meta")] ExportMetadata Meta,
        [property: JsonPropertyName("findings")] IReadOnlyList<ExportedFinding> Findings);
}
