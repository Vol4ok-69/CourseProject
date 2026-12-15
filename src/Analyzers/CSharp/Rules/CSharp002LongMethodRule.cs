using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

public class CSharp002LongMethodRule
{
    public const string RuleCode = "CSHARP002";

    public static readonly int DefaultMaxLines =
        RuleConfigurationCatalog.GetDefaultInt(RuleCode, "maxLines");

    public static readonly bool DefaultIgnoreBlankAndComments =
        RuleConfigurationCatalog.GetDefaultBool(RuleCode, "ignoreBlankAndComments");

    public IReadOnlyList<AnalyzerFinding> Analyze(SyntaxNode root, string filePath) =>
        Analyze(root, filePath, DefaultMaxLines, DefaultIgnoreBlankAndComments);

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        int? maxLines = null,
        bool? ignoreBlankAndComments = null)
    {
        var effectiveMaxLines = maxLines ?? DefaultMaxLines;
        var effectiveIgnoreBlankAndComments = ignoreBlankAndComments ?? DefaultIgnoreBlankAndComments;
        var findings = new List<AnalyzerFinding>();
        var methods = root.DescendantNodes().OfType<MethodDeclarationSyntax>();

        foreach (var method in methods)
        {
            var lineCount = LineCounter.CountLines(method, effectiveIgnoreBlankAndComments);

            if (lineCount <= effectiveMaxLines)
            {
                continue;
            }

            var lineSpan = method.GetLocation().GetLineSpan();
            var startLine = lineSpan.StartLinePosition.Line + 1;
            var startColumn = lineSpan.StartLinePosition.Character + 1;

            findings.Add(new AnalyzerFinding
            {
                FilePath = filePath,
                LineNumber = startLine,
                ColumnNumber = startColumn,
                Rule = RuleCode,
                Message = $"Метод '{method.Identifier.Text}' содержит {lineCount} строк.",
                Severity = Severity.Warning,
                Recommendation = $"Разделить метод '{method.Identifier.Text}' на несколько методов с более узкой ответственностью."
            });
        }

        return findings;
    }
}
