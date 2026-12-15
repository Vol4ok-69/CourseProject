using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

public class LongMethodRule
{
    public const int DefaultMaxLines = 90;
    public const bool DefaultIgnoreBlankAndComments = true;

    public IReadOnlyList<AnalyzerFinding> Analyze(SyntaxNode root, string filePath) =>
        Analyze(root, filePath, DefaultMaxLines, DefaultIgnoreBlankAndComments);

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        int maxLines = DefaultMaxLines,
        bool ignoreBlankAndComments = DefaultIgnoreBlankAndComments)
    {
        var findings = new List<AnalyzerFinding>();
        var methods = root.DescendantNodes().OfType<MethodDeclarationSyntax>();

        foreach (var method in methods)
        {
            var lineCount = LineCounter.CountLines(method, ignoreBlankAndComments);

            if (lineCount <= maxLines)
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
                Rule = "CSHARP002",
                Message = $"Метод '{method.Identifier.Text}' содержит {lineCount} строк.",
                Severity = Severity.Warning,
                Recommendation = $"Разделить метод '{method.Identifier.Text}' на несколько методов с более узкой ответственностью."
            });
        }

        return findings;
    }
}
