using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

public class CSharp001LargeClassRule
{
    public const string RuleCode = "CSHARP001";

    public static readonly int DefaultMaxLines =
        RuleConfigurationCatalog.GetDefaultInt(RuleCode, "maxLines");

    public static readonly bool DefaultIgnoreBlankAndComments =
        RuleConfigurationCatalog.GetDefaultBool(RuleCode, "ignoreBlankAndComments");

    public static readonly bool DefaultIgnoreGeneratedFiles =
        RuleConfigurationCatalog.GetDefaultBool(RuleCode, "ignoreGeneratedFiles");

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
        int? maxLines = null,
        bool? ignoreBlankAndComments = null,
        bool? ignoreGeneratedFiles = null,
        string? sourceCode = null)
    {
        var effectiveMaxLines = maxLines ?? DefaultMaxLines;
        var effectiveIgnoreBlankAndComments = ignoreBlankAndComments ?? DefaultIgnoreBlankAndComments;
        var effectiveIgnoreGeneratedFiles = ignoreGeneratedFiles ?? DefaultIgnoreGeneratedFiles;

        if (effectiveIgnoreGeneratedFiles && LineCounter.IsGeneratedFile(filePath, sourceCode ?? root.SyntaxTree?.GetText().ToString()))
        {
            return [];
        }

        var findings = new List<AnalyzerFinding>();
        var classes = root.DescendantNodes().OfType<ClassDeclarationSyntax>();

        foreach (var classDeclaration in classes)
        {
            var lineCount = LineCounter.CountLines(classDeclaration, effectiveIgnoreBlankAndComments);

            if (lineCount <= effectiveMaxLines)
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
