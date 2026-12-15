using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.SecurityAnalyzer.Rules;

/// <summary>
/// SEC006: Обнаружение небезопасной десериализации (BinaryFormatter, SoapFormatter и др., а также TypeNameHandling в Newtonsoft.Json).
/// </summary>
public sealed class Sec006UnsafeDeserializationRule : ISecurityRule
{
    public const string RuleCode = "SEC006";

    private static readonly HashSet<string> UnsafeFormatterNames = new(StringComparer.Ordinal)
    {
        "BinaryFormatter",
        "SoapFormatter",
        "NetDataContractSerializer",
        "LosFormatter",
        "ObjectStateFormatter"
    };

    private static readonly HashSet<string> UnsafeTypeNameHandlingValues = new(StringComparer.Ordinal)
    {
        "All",
        "Auto",
        "Objects",
        "Arrays"
    };

    public IReadOnlyList<AnalyzerFinding> Analyze(SyntaxNode root, string filePath)
    {
        var findings = new List<AnalyzerFinding>();
        var reportedPositions = new HashSet<(int Line, int Column)>();

        foreach (var creation in root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
        {
            var typeName = ExtractSimpleTypeName(creation.Type);
            if (typeName is not null && UnsafeFormatterNames.Contains(typeName))
            {
                AddFinding(
                    findings,
                    reportedPositions,
                    creation,
                    filePath,
                    $"Обнаружено использование небезопасного сериализатора '{typeName}'.");
            }
        }

        foreach (var memberAccess in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
        {
            var exprText = memberAccess.Expression.ToString();
            var memberName = memberAccess.Name.Identifier.Text;

            if (UnsafeFormatterNames.Contains(exprText) ||
                (exprText.EndsWith("TypeNameHandling", StringComparison.Ordinal) &&
                 UnsafeTypeNameHandlingValues.Contains(memberName)))
            {
                AddFinding(
                    findings,
                    reportedPositions,
                    memberAccess,
                    filePath,
                    $"Обнаружена небезопасная настройка десериализации '{exprText}.{memberName}'.");
            }
        }

        return findings;
    }

    private static string? ExtractSimpleTypeName(TypeSyntax typeSyntax) => typeSyntax switch
    {
        IdentifierNameSyntax id => id.Identifier.Text,
        QualifiedNameSyntax qualified => qualified.Right.Identifier.Text,
        _ => null
    };

    private static void AddFinding(
        List<AnalyzerFinding> findings,
        HashSet<(int Line, int Column)> reportedPositions,
        SyntaxNode node,
        string filePath,
        string message)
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
            Message = message,
            Severity = Severity.Critical,
            Recommendation = "Используйте безопасные сериализаторы (System.Text.Json) и избегайте включения TypeNameHandling (кроме TypeNameHandling.None)."
        });
    }
}
