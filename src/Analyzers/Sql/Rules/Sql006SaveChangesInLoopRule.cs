using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.SqlAnalyzer.Rules;

/// <summary>
/// SQL006: Обнаружение вызовов SaveChanges / SaveChangesAsync внутри циклов.
/// </summary>
public sealed class Sql006SaveChangesInLoopRule : ISqlRule
{
    public const string RuleCode = "SQL006";

    public IReadOnlyList<AnalyzerFinding> Analyze(SyntaxNode root, string filePath)
    {
        var findings = new List<AnalyzerFinding>();
        var reportedPositions = new HashSet<(int Line, int Column)>();

        foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
            {
                continue;
            }

            var methodName = memberAccess.Name.Identifier.Text;
            if (methodName is not ("SaveChanges" or "SaveChangesAsync"))
            {
                continue;
            }

            if (!IsDirectlyInsideLoop(invocation))
            {
                continue;
            }

            var pos = invocation.GetLocation().GetLineSpan().StartLinePosition;
            var line = pos.Line + 1;
            var column = pos.Character + 1;

            if (!reportedPositions.Add((line, column)))
            {
                continue;
            }

            findings.Add(new AnalyzerFinding
            {
                FilePath = filePath,
                LineNumber = line,
                ColumnNumber = column,
                Rule = RuleCode,
                Message = $"Вызов '{methodName}()' выполняется внутри цикла.",
                Severity = Severity.Warning,
                Recommendation = "Накапливайте изменения и вызывайте SaveChanges()/SaveChangesAsync() однократно после завершения цикла."
            });
        }

        return findings;
    }

    private static bool IsDirectlyInsideLoop(SyntaxNode node)
    {
        foreach (var ancestor in node.Ancestors())
        {
            if (ancestor is LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax or MethodDeclarationSyntax)
            {
                return false;
            }

            if (ancestor is ForStatementSyntax or ForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax)
            {
                return true;
            }
        }

        return false;
    }
}
