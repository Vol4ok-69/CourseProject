using NetScope.Backend.Application.Analyzers;

namespace NetScope.Analyzers.SecurityAnalyzer.Rules;

public interface IConfigSecurityRule
{
    IReadOnlyList<AnalyzerFinding> Analyze(string jsonContent, string filePath);
}
