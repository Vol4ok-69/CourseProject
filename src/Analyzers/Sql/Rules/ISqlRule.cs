using NetScope.Backend.Application.Analyzers;
using Microsoft.CodeAnalysis;

namespace NetScope.Analyzers.SqlAnalyzer.Rules;

public interface ISqlRule
{
    IReadOnlyList<AnalyzerFinding> Analyze(SyntaxNode root, string filePath);
}
