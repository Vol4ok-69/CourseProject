using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

/// <summary>
/// CSHARP005: Обнаружение пустых блоков catch.
/// </summary>
public sealed class CSharp005EmptyCatchBlockRule
{
    public const string RuleCode = "CSHARP005";
    public static readonly bool DefaultAllowCommentOnly =
        RuleConfigurationCatalog.GetDefaultBool(RuleCode, "allowCommentOnly");

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        bool? allowCommentOnly = null,
        IReadOnlyList<string>? ignoredExceptions = null,
        string? sourceCode = null)
    {
        var effectiveAllowCommentOnly = allowCommentOnly ?? DefaultAllowCommentOnly;
        if (LineCounter.IsGeneratedFile(filePath, sourceCode))
        {
            return [];
        }

        var ignoredSet = BuildIgnoredSet(ignoredExceptions);
        var findings = new List<AnalyzerFinding>();

        foreach (var catchClause in root.DescendantNodes().OfType<CatchClauseSyntax>())
        {
            if (catchClause.Block.Statements.Count > 0)
            {
                continue;
            }

            if (effectiveAllowCommentOnly && HasCommentTrivia(catchClause.Block))
            {
                continue;
            }

            var exceptionTypeName = catchClause.Declaration?.Type.ToString().Trim();
            if (!string.IsNullOrEmpty(exceptionTypeName) && IsIgnoredException(exceptionTypeName, ignoredSet))
            {
                continue;
            }

            var pos = catchClause.CatchKeyword.GetLocation().GetLineSpan().StartLinePosition;
            findings.Add(new AnalyzerFinding
            {
                FilePath = filePath,
                LineNumber = pos.Line + 1,
                ColumnNumber = pos.Character + 1,
                Rule = RuleCode,
                Message = "Обнаружен пустой блок catch без обработки или логирования исключения.",
                Severity = Severity.Warning,
                Recommendation = "Залогируйте исключение, выполните корректную обработку или пробросьте его дальше с помощью throw;."
            });
        }

        return findings;
    }

    private static bool HasCommentTrivia(BlockSyntax block)
    {
        var trivia = block.OpenBraceToken.TrailingTrivia
            .Concat(block.CloseBraceToken.LeadingTrivia);

        return trivia.Any(t =>
            t.IsKind(SyntaxKind.SingleLineCommentTrivia) ||
            t.IsKind(SyntaxKind.MultiLineCommentTrivia));
    }

    private static HashSet<string>? BuildIgnoredSet(IReadOnlyList<string>? ignoredExceptions)
    {
        if (ignoredExceptions is null || ignoredExceptions.Count == 0)
        {
            return null;
        }

        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in ignoredExceptions)
        {
            var trimmed = item?.Trim();
            if (!string.IsNullOrEmpty(trimmed))
            {
                set.Add(trimmed);
            }
        }

        return set.Count > 0 ? set : null;
    }

    private static bool IsIgnoredException(string exceptionTypeName, HashSet<string>? ignoredSet)
    {
        if (ignoredSet is null)
        {
            return false;
        }

        if (ignoredSet.Contains(exceptionTypeName))
        {
            return true;
        }

        var lastDot = exceptionTypeName.LastIndexOf('.');
        if (lastDot >= 0 && lastDot + 1 < exceptionTypeName.Length)
        {
            return ignoredSet.Contains(exceptionTypeName[(lastDot + 1)..]);
        }

        return false;
    }
}
