using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Enums;
using Xunit;

namespace NetScope.Backend.Tests.Unit;

public sealed class AnalysisComparisonCalculatorTests
{
    [Fact]
    public void Compare_EmptyReports_ReturnsEmptyListsAndZeroSummary()
    {
        var (added, resolved, unchanged, summary) = AnalysisComparisonCalculator.Compare([], []);

        Assert.Empty(added);
        Assert.Empty(resolved);
        Assert.Empty(unchanged);
        Assert.Equal(0, summary.BaseTotalCount);
        Assert.Equal(0, summary.TargetTotalCount);
        Assert.Equal(0, summary.AddedCount);
        Assert.Equal(0, summary.ResolvedCount);
        Assert.Equal(0, summary.UnchangedCount);
        Assert.Equal(0, summary.NetDelta);
    }

    [Fact]
    public void Compare_IdenticalReports_ClassifiesAllAsUnchangedAndUsesTargetInstances()
    {
        var baseItems = new List<AnalysisResultDto>
        {
            CreateFinding(1, "src/A.cs", 10, "CSHARP001", "Large class", Severity.Warning, "CS01")
        };
        var targetItems = new List<AnalysisResultDto>
        {
            CreateFinding(101, "src/A.cs", 10, "CSHARP001", "Large class", Severity.Warning, "CS01")
        };

        var (added, resolved, unchanged, summary) = AnalysisComparisonCalculator.Compare(baseItems, targetItems);

        Assert.Empty(added);
        Assert.Empty(resolved);
        Assert.Single(unchanged);
        Assert.Equal(101, unchanged[0].Id);
        Assert.Equal(1, summary.UnchangedCount);
        Assert.Equal(0, summary.NetDelta);
        Assert.Equal(1, summary.UnchangedBySeverity.Warning);
    }

    [Fact]
    public void Compare_AddedAndResolved_ComputesNetDeltaAndSeverityCounts()
    {
        var baseItems = new List<AnalysisResultDto>
        {
            CreateFinding(1, "src/A.cs", 10, "SQL001", "Unsafe SQL", Severity.Critical),
            CreateFinding(2, "src/B.cs", 20, "CSHARP002", "Long method", Severity.Warning)
        };
        var targetItems = new List<AnalysisResultDto>
        {
            CreateFinding(10, "src/B.cs", 20, "CSHARP002", "Long method", Severity.Warning),
            CreateFinding(11, "src/C.cs", 5, "SEC001", "Secret", Severity.Error),
            CreateFinding(12, "src/D.cs", 1, "DB06", "Unbounded string", Severity.Info)
        };

        var (added, resolved, unchanged, summary) = AnalysisComparisonCalculator.Compare(baseItems, targetItems);

        Assert.Equal(2, added.Count);
        Assert.Single(resolved);
        Assert.Single(unchanged);
        Assert.Equal(2, summary.BaseTotalCount);
        Assert.Equal(3, summary.TargetTotalCount);
        Assert.Equal(2, summary.AddedCount);
        Assert.Equal(1, summary.ResolvedCount);
        Assert.Equal(1, summary.UnchangedCount);
        Assert.Equal(1, summary.NetDelta);
        Assert.Equal(1, summary.AddedBySeverity.Error);
        Assert.Equal(1, summary.AddedBySeverity.Info);
        Assert.Equal(1, summary.ResolvedBySeverity.Critical);
        Assert.Equal(1, summary.UnchangedBySeverity.Warning);
    }

    [Fact]
    public void Compare_Pass2_MatchesShiftedLineNumbersAndUsesTargetInstance()
    {
        var baseItems = new List<AnalysisResultDto>
        {
            CreateFinding(1, "src/Service.cs", 10, "CSHARP002", "Long method", Severity.Warning)
        };
        var targetItems = new List<AnalysisResultDto>
        {
            CreateFinding(55, "src/Service.cs", 28, "CSHARP002", "Long method", Severity.Warning)
        };

        var (added, resolved, unchanged, summary) = AnalysisComparisonCalculator.Compare(baseItems, targetItems);

        Assert.Empty(added);
        Assert.Empty(resolved);
        Assert.Single(unchanged);
        Assert.Equal(55, unchanged[0].Id);
        Assert.Equal(28, unchanged[0].LineNumber);
        Assert.Equal(0, summary.NetDelta);
    }

    [Fact]
    public void Compare_DuplicatesMultiset_PreservesExactMultiplicity()
    {
        var baseItems = new List<AnalysisResultDto>
        {
            CreateFinding(1, "src/Dup.cs", 10, "SQL002", "SELECT *", Severity.Warning),
            CreateFinding(2, "src/Dup.cs", 10, "SQL002", "SELECT *", Severity.Warning)
        };
        var targetItems = new List<AnalysisResultDto>
        {
            CreateFinding(10, "src/Dup.cs", 10, "SQL002", "SELECT *", Severity.Warning),
            CreateFinding(11, "src/Dup.cs", 10, "SQL002", "SELECT *", Severity.Warning),
            CreateFinding(12, "src/Dup.cs", 10, "SQL002", "SELECT *", Severity.Warning)
        };

        var (added, resolved, unchanged, summary) = AnalysisComparisonCalculator.Compare(baseItems, targetItems);

        Assert.Single(added);
        Assert.Equal(12, added[0].Id);
        Assert.Empty(resolved);
        Assert.Equal(2, unchanged.Count);
        Assert.Equal(1, summary.NetDelta);
    }

    [Fact]
    public void Compare_NormalizesFilePaths_AcrossSlashesPrefixesAndCase()
    {
        var baseItems = new List<AnalysisResultDto>
        {
            CreateFinding(1, @".\src\Sub\File.cs", 12, "SEC004", "Weak crypto", Severity.Error)
        };
        var targetItems = new List<AnalysisResultDto>
        {
            CreateFinding(9, "/SRC/sub/file.cs", 12, "SEC004", "Weak crypto", Severity.Error)
        };

        var (added, resolved, unchanged, _) = AnalysisComparisonCalculator.Compare(baseItems, targetItems);

        Assert.Empty(added);
        Assert.Empty(resolved);
        Assert.Single(unchanged);
        Assert.Equal(9, unchanged[0].Id);
    }

    [Fact]
    public void Compare_SortsDeterministically_BySeverityDescPathAscLineAscRuleAscIdAsc()
    {
        var targetItems = new List<AnalysisResultDto>
        {
            CreateFinding(5, "src/b.cs", 1, "RULE_A", "m1", Severity.Info),
            CreateFinding(2, "src/b.cs", 10, "RULE_B", "m2", Severity.Error),
            CreateFinding(1, "src/a.cs", 10, "RULE_B", "m3", Severity.Error),
            CreateFinding(4, "src/a.cs", 5, "RULE_B", "m4", Severity.Error),
            CreateFinding(3, "src/a.cs", 5, "RULE_A", "m5", Severity.Error),
            CreateFinding(7, "src/a.cs", 5, "RULE_A", "m6", Severity.Error),
            CreateFinding(6, "src/z.cs", 99, "RULE_Z", "m7", Severity.Critical)
        };

        var (added, _, _, _) = AnalysisComparisonCalculator.Compare([], targetItems);

        Assert.Equal([6, 3, 7, 4, 1, 2, 5], added.Select(x => x.Id).ToArray());
    }

    private static AnalysisResultDto CreateFinding(
        int id,
        string filePath,
        int lineNumber,
        string rule,
        string message,
        Severity severity,
        string? diagnosticCode = null)
        => new()
        {
            Id = id,
            FilePath = filePath,
            LineNumber = lineNumber,
            DiagnosticCode = diagnosticCode,
            Rule = rule,
            Message = message,
            Severity = severity,
            AnalyzerType = AnalyzerType.CSharp
        };
}
