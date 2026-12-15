using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

public class LargeClassRule
{
    public const int DefaultMaxLines = 800;
    public const bool DefaultIgnoreBlankAndComments = true;
    public const bool DefaultIgnoreGeneratedFiles = true;

    public IReadOnlyList<AnalyzerFinding> Analyze(SyntaxNode root, string filePath) =>
        Analyze(
            root,
            filePath,
            DefaultMaxLines,
            DefaultIgnoreBlankAndComments,
            DefaultIgnoreGeneratedFiles,
            sourceCode: null);

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        int maxLines = DefaultMaxLines,
        bool ignoreBlankAndComments = DefaultIgnoreBlankAndComments,
        bool ignoreGeneratedFiles = DefaultIgnoreGeneratedFiles,
        string? sourceCode = null)
    {
        if (ignoreGeneratedFiles && LineCounter.IsGeneratedFile(filePath, sourceCode ?? root.SyntaxTree?.GetText().ToString()))
        {
            return [];
        }

        var findings = new List<AnalyzerFinding>();
        var classes = root.DescendantNodes().OfType<ClassDeclarationSyntax>();

        foreach (var classDeclaration in classes)
        {
            var lineCount = LineCounter.CountLines(classDeclaration, ignoreBlankAndComments);

            if (lineCount <= maxLines)
            {
                continue;
            }

            var lineSpan = classDeclaration.GetLocation().GetLineSpan();
            var startLine = lineSpan.StartLinePosition.Line + 1;
            var startColumn = lineSpan.StartLinePosition.Character + 1;

            findings.Add(new AnalyzerFinding
            {
                FilePath = filePath,
                LineNumber = startLine,
                ColumnNumber = startColumn,
                Rule = "CSHARP001",
                Message = $"Класс '{classDeclaration.Identifier.Text}' содержит {lineCount} строк.",
                Severity = Severity.Warning,
                Recommendation = $"Разделить класс '{classDeclaration.Identifier.Text}' на несколько классов с более узкой ответственностью."
            });
        }

        return findings;
    }
}
