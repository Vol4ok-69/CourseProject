using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.SecurityAnalyzer.Rules;

/// <summary>
/// SEC008: Обнаружение использования System.Random в чувствительном к безопасности контексте.
/// </summary>
public sealed class Sec008WeakRandomRule : ISecurityRule
{
    public const string RuleCode = "SEC008";

    public static readonly IReadOnlyList<string> DefaultSensitiveKeywords =
    [
        "token",
        "secret",
        "key",
        "password",
        "salt",
        "otp",
        "nonce"
    ];

    public IReadOnlyList<AnalyzerFinding> Analyze(SyntaxNode root, string filePath) =>
        Analyze(root, filePath, DefaultSensitiveKeywords);

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        IReadOnlyList<string>? sensitiveKeywords)
    {
        var keywords = sensitiveKeywords is { Count: > 0 }
            ? sensitiveKeywords.Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k.Trim()).ToArray()
            : [.. DefaultSensitiveKeywords];

        if (keywords.Length == 0)
        {
            return [];
        }

        var findings = new List<AnalyzerFinding>();
        var reportedPositions = new HashSet<(int Line, int Column)>();

        foreach (var creation in root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
        {
            if (!IsRandomType(creation.Type))
            {
                continue;
            }

            if (IsInSensitiveContext(creation, keywords))
            {
                Report(findings, reportedPositions, creation, filePath);
            }
        }

        foreach (var memberAccess in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            if (memberAccess.Name.Identifier.Text == "Shared" &&
                IsRandomIdentifier(memberAccess.Expression) &&
                IsInSensitiveContext(memberAccess, keywords))
            {
                Report(findings, reportedPositions, memberAccess, filePath);
            }
        }

        return findings;
    }

    private static bool IsRandomType(TypeSyntax typeSyntax)
    {
        var name = typeSyntax switch
        {
            IdentifierNameSyntax id => id.Identifier.Text,
            QualifiedNameSyntax qualified => qualified.Right.Identifier.Text,
            _ => string.Empty
        };

        return name == "Random";
    }

    private static bool IsRandomIdentifier(ExpressionSyntax expression)
    {
        var text = expression.ToString();
        return text.Equals("Random", StringComparison.Ordinal) ||
               text.Equals("System.Random", StringComparison.Ordinal);
    }

    private static bool IsInSensitiveContext(SyntaxNode node, string[] keywords)
    {
        foreach (var ancestor in node.Ancestors())
        {
            switch (ancestor)
            {
                case VariableDeclaratorSyntax declarator when ContainsKeyword(declarator.Identifier.Text, keywords):
                    return true;
                case PropertyDeclarationSyntax property when ContainsKeyword(property.Identifier.Text, keywords):
                    return true;
                case AssignmentExpressionSyntax assignment when ContainsKeyword(assignment.Left.ToString(), keywords):
                    return true;
                case LocalFunctionStatementSyntax localFunc when ContainsKeyword(localFunc.Identifier.Text, keywords):
                    return true;
                case MethodDeclarationSyntax method:
                    return ContainsKeyword(method.Identifier.Text, keywords);
            }
        }

        return false;
    }

    private static bool ContainsKeyword(string name, string[] keywords)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        foreach (var keyword in keywords)
        {
            if (name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static void Report(
        List<AnalyzerFinding> findings,
        HashSet<(int Line, int Column)> reportedPositions,
        SyntaxNode node,
        string filePath)
    {
        var pos = node.GetLocation().GetLineSpan().StartLinePosition;
        var line = pos.Line + 1;
        var column = pos.Character + 1;

        if (!reportedPositions.Add((line, column)))
        {
            return;
        }

        findings.Add(new AnalyzerFinding
        {
            FilePath = filePath,
            LineNumber = line,
            ColumnNumber = column,
            Rule = RuleCode,
            Message = "Обнаружено использование некриптостойкого генератора System.Random в контексте безопасности.",
            Severity = Severity.Warning,
            Recommendation = "Используйте криптографически стойкий генератор System.Security.Cryptography.RandomNumberGenerator."
        });
    }
}
