using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Domain.Enums;

namespace NetScope.Backend.Application.Services;

/// <summary>
/// Вычисляет детерминированное различие (diff) между результатами двух завершённых анализов.
/// </summary>
public static class AnalysisComparisonCalculator
{
    /// <summary>
    /// Выполняет двухпроходное multiset-сопоставление замечаний базового и целевого анализов.
    /// </summary>
    /// <param name="baseResults">Замечания базового анализа.</param>
    /// <param name="targetResults">Замечания целевого анализа.</param>
    /// <returns>Отсортированные списки добавленных, устранённых и неизменившихся замечаний вместе со сводкой.</returns>
    public static (
        IReadOnlyList<AnalysisResultDto> Added,
        IReadOnlyList<AnalysisResultDto> Resolved,
        IReadOnlyList<AnalysisResultDto> Unchanged,
        AnalysisComparisonSummaryDto Summary) Compare(
        IReadOnlyList<AnalysisResultDto> baseResults,
        IReadOnlyList<AnalysisResultDto> targetResults)
    {
        ArgumentNullException.ThrowIfNull(baseResults);
        ArgumentNullException.ThrowIfNull(targetResults);

        var unchanged = new List<AnalysisResultDto>();
        var remainingBase = new List<AnalysisResultDto>(baseResults.Count);
        var remainingTarget = new List<AnalysisResultDto>();

        // Проход 1: точное совпадение (Rule, NormalizedFilePath, DiagnosticCode, LineNumber, Message).
        var baseExactQueues = new Dictionary<ExactMatchKey, Queue<AnalysisResultDto>>(ExactMatchKeyComparer.Instance);
        foreach (var item in baseResults)
        {
            var key = CreateExactKey(item);
            if (!baseExactQueues.TryGetValue(key, out var queue))
            {
                queue = new Queue<AnalysisResultDto>();
                baseExactQueues[key] = queue;
            }

            queue.Enqueue(item);
        }

        foreach (var targetItem in targetResults)
        {
            var key = CreateExactKey(targetItem);
            if (baseExactQueues.TryGetValue(key, out var queue) && queue.Count > 0)
            {
                queue.Dequeue();
                unchanged.Add(targetItem);
            }
            else
            {
                remainingTarget.Add(targetItem);
            }
        }

        foreach (var queue in baseExactQueues.Values)
        {
            remainingBase.AddRange(queue);
        }

        // Проход 2: совпадение со смещённой строкой среди оставшихся (Rule, NormalizedFilePath, DiagnosticCode, Message).
        var baseShiftedQueues = new Dictionary<ShiftedMatchKey, Queue<AnalysisResultDto>>(ShiftedMatchKeyComparer.Instance);
        foreach (var item in remainingBase)
        {
            var key = CreateShiftedKey(item);
            if (!baseShiftedQueues.TryGetValue(key, out var queue))
            {
                queue = new Queue<AnalysisResultDto>();
                baseShiftedQueues[key] = queue;
            }

            queue.Enqueue(item);
        }

        var added = new List<AnalysisResultDto>();
        foreach (var targetItem in remainingTarget)
        {
            var key = CreateShiftedKey(targetItem);
            if (baseShiftedQueues.TryGetValue(key, out var queue) && queue.Count > 0)
            {
                queue.Dequeue();
                unchanged.Add(targetItem);
            }
            else
            {
                added.Add(targetItem);
            }
        }

        var resolved = new List<AnalysisResultDto>();
        foreach (var queue in baseShiftedQueues.Values)
        {
            resolved.AddRange(queue);
        }

        var sortedAdded = SortResults(added);
        var sortedResolved = SortResults(resolved);
        var sortedUnchanged = SortResults(unchanged);

        var summary = new AnalysisComparisonSummaryDto
        {
            BaseTotalCount = baseResults.Count,
            TargetTotalCount = targetResults.Count,
            AddedCount = sortedAdded.Count,
            ResolvedCount = sortedResolved.Count,
            UnchangedCount = sortedUnchanged.Count,
            NetDelta = sortedAdded.Count - sortedResolved.Count,
            AddedBySeverity = CountBySeverity(sortedAdded),
            ResolvedBySeverity = CountBySeverity(sortedResolved),
            UnchangedBySeverity = CountBySeverity(sortedUnchanged)
        };

        return (sortedAdded, sortedResolved, sortedUnchanged, summary);
    }

    /// <summary>
    /// Нормализует путь к файлу для кроссплатформенного сопоставления.
    /// </summary>
    public static string NormalizeFilePath(string? filePath)
    {
        if (string.IsNullOrEmpty(filePath))
            return string.Empty;

        var normalized = filePath.Replace('\\', '/');

        while (true)
        {
            if (normalized.StartsWith("./", StringComparison.Ordinal))
            {
                normalized = normalized[2..];
            }
            else if (normalized.StartsWith('/'))
            {
                normalized = normalized[1..];
            }
            else
            {
                break;
            }
        }

        return normalized;
    }

    private static ExactMatchKey CreateExactKey(AnalysisResultDto item) => new(
        item.Rule,
        NormalizeFilePath(item.FilePath),
        item.DiagnosticCode ?? string.Empty,
        item.LineNumber,
        item.Message);

    private static ShiftedMatchKey CreateShiftedKey(AnalysisResultDto item) => new(
        item.Rule,
        NormalizeFilePath(item.FilePath),
        item.DiagnosticCode ?? string.Empty,
        item.Message);

    private static IReadOnlyList<AnalysisResultDto> SortResults(List<AnalysisResultDto> results)
    {
        results.Sort((left, right) =>
        {
            var severityCompare = right.Severity.CompareTo(left.Severity);
            if (severityCompare != 0)
                return severityCompare;

            var pathCompare = StringComparer.OrdinalIgnoreCase.Compare(left.FilePath, right.FilePath);
            if (pathCompare != 0)
                return pathCompare;

            var lineCompare = left.LineNumber.CompareTo(right.LineNumber);
            if (lineCompare != 0)
                return lineCompare;

            var ruleCompare = StringComparer.Ordinal.Compare(left.Rule, right.Rule);
            if (ruleCompare != 0)
                return ruleCompare;

            return left.Id.CompareTo(right.Id);
        });

        return results;
    }

    private static SeverityCountsDto CountBySeverity(IReadOnlyList<AnalysisResultDto> results)
    {
        var counts = new SeverityCountsDto();

        foreach (var item in results)
        {
            switch (item.Severity)
            {
                case Severity.Critical:
                    counts.Critical++;
                    break;
                case Severity.Error:
                    counts.Error++;
                    break;
                case Severity.Warning:
                    counts.Warning++;
                    break;
                case Severity.Info:
                    counts.Info++;
                    break;
            }
        }

        return counts;
    }

    private readonly record struct ExactMatchKey(
        string Rule,
        string NormalizedFilePath,
        string DiagnosticCode,
        int LineNumber,
        string Message);

    private readonly record struct ShiftedMatchKey(
        string Rule,
        string NormalizedFilePath,
        string DiagnosticCode,
        string Message);

    private sealed class ExactMatchKeyComparer : IEqualityComparer<ExactMatchKey>
    {
        public static readonly ExactMatchKeyComparer Instance = new();

        public bool Equals(ExactMatchKey x, ExactMatchKey y) =>
            StringComparer.Ordinal.Equals(x.Rule, y.Rule) &&
            StringComparer.OrdinalIgnoreCase.Equals(x.NormalizedFilePath, y.NormalizedFilePath) &&
            StringComparer.Ordinal.Equals(x.DiagnosticCode, y.DiagnosticCode) &&
            x.LineNumber == y.LineNumber &&
            StringComparer.Ordinal.Equals(x.Message, y.Message);

        public int GetHashCode(ExactMatchKey obj)
        {
            var hash = new HashCode();
            hash.Add(obj.Rule, StringComparer.Ordinal);
            hash.Add(obj.NormalizedFilePath, StringComparer.OrdinalIgnoreCase);
            hash.Add(obj.DiagnosticCode, StringComparer.Ordinal);
            hash.Add(obj.LineNumber);
            hash.Add(obj.Message, StringComparer.Ordinal);
            return hash.ToHashCode();
        }
    }

    private sealed class ShiftedMatchKeyComparer : IEqualityComparer<ShiftedMatchKey>
    {
        public static readonly ShiftedMatchKeyComparer Instance = new();

        public bool Equals(ShiftedMatchKey x, ShiftedMatchKey y) =>
            StringComparer.Ordinal.Equals(x.Rule, y.Rule) &&
            StringComparer.OrdinalIgnoreCase.Equals(x.NormalizedFilePath, y.NormalizedFilePath) &&
            StringComparer.Ordinal.Equals(x.DiagnosticCode, y.DiagnosticCode) &&
            StringComparer.Ordinal.Equals(x.Message, y.Message);

        public int GetHashCode(ShiftedMatchKey obj)
        {
            var hash = new HashCode();
            hash.Add(obj.Rule, StringComparer.Ordinal);
            hash.Add(obj.NormalizedFilePath, StringComparer.OrdinalIgnoreCase);
            hash.Add(obj.DiagnosticCode, StringComparer.Ordinal);
            hash.Add(obj.Message, StringComparer.Ordinal);
            return hash.ToHashCode();
        }
    }
}
