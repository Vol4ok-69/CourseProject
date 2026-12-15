using System.Globalization;
using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

/// <summary>
/// CSHARP009: Синтаксические ошибки (и при необходимости предупреждения) компилятора Roslyn.
/// </summary>
public sealed class CSharp009RoslynSyntaxErrorsRule
{
    public const string RuleCode = "CSHARP009";
    public static readonly bool DefaultIncludeWarnings =
        RuleConfigurationCatalog.GetDefaultBool(RuleCode, "includeWarnings");

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxTree tree,
        string filePath,
        bool? includeWarnings = null,
        string? sourceCode = null,
        CancellationToken cancellationToken = default)
    {
        var effectiveIncludeWarnings = includeWarnings ?? DefaultIncludeWarnings;
        if (LineCounter.IsGeneratedFile(filePath, sourceCode))
        {
            return [];
        }

        var findings = new List<AnalyzerFinding>();

        foreach (var diagnostic in tree.GetDiagnostics(cancellationToken))
        {
            var isError = diagnostic.Severity == DiagnosticSeverity.Error;
            var isWarning = diagnostic.Severity == DiagnosticSeverity.Warning;

            if (!isError && !(effectiveIncludeWarnings && isWarning))
            {
                continue;
            }

            var lineSpan = diagnostic.Location.GetLineSpan();
            var startLine = lineSpan.StartLinePosition.Line + 1;
            var startColumn = lineSpan.StartLinePosition.Character + 1;
            var message = diagnostic.GetMessage(CultureInfo.CurrentCulture);

            findings.Add(new AnalyzerFinding
            {
                FilePath = filePath,
                LineNumber = startLine,
                ColumnNumber = startColumn,
                DiagnosticCode = diagnostic.Id,
                Rule = RuleCode,
                Message = $"[{diagnostic.Id}] {message}",
                Severity = isError ? Severity.Error : Severity.Warning,
                Recommendation = "Исправьте синтаксическую ошибку C#, указанную диагностикой компилятора Roslyn."
            });
        }

        return findings;
    }
}
