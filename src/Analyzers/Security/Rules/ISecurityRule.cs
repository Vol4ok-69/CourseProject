using NetScope.Backend.Application.Analyzers;
using Microsoft.CodeAnalysis;

namespace NetScope.Analyzers.SecurityAnalyzer.Rules;

public interface ISecurityRule
{
    IReadOnlyList<AnalyzerFinding> Analyze(SyntaxNode root, string filePath);
}
