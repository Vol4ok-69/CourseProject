using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.SqlAnalyzer.Rules;

/// <summary>
/// SQL004: Обнаружение преждевременной материализации (.ToList/.ToArray) до фильтрации или сортировки.
/// </summary>
public sealed class Sql004PrematureMaterializationRule : ISqlRule
{
    public const string RuleCode = "SQL004";

    private static readonly HashSet<string> MaterializationMethods = new(StringComparer.Ordinal)
    {
        "ToList",
        "ToListAsync",
        "ToArray",
        "ToArrayAsync"
    };

    private static readonly HashSet<string> QueryMethods = new(StringComparer.Ordinal)
    {
        "Where",
        "OrderBy",
        "OrderByDescending",
        "Take",
        "Skip",
        "First",
        "FirstOrDefault",
        "Single",
        "SingleOrDefault",
        "Any",
        "Count"
    };

    public IReadOnlyList<AnalyzerFinding> Analyze(SyntaxNode root, string filePath)
    {
        var findings = new List<AnalyzerFinding>();
        var reportedPositions = new HashSet<(int Line, int Column)>();

        foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is not MemberAccessExpressionSyntax outerMember)
            {
                continue;
            }

            var outerMethod = outerMember.Name.Identifier.Text;
            if (!QueryMethods.Contains(outerMethod))
            {
                continue;
            }

            if (TryFindPriorMaterialization(outerMember.Expression, out var materializationMethod))
            {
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
                    Message = $"Преждевременная материализация '{materializationMethod}()' выполнена до операции '{outerMethod}()'.",
                    Severity = Severity.Warning,
                    Recommendation = "Выполняйте фильтрацию, сортировку и ограничение выборки (Where, OrderBy, Take, FirstOrDefault) на стороне IQueryable до вызова ToList()/ToArray()."
                });
            }
        }

        return findings;
    }

    private static bool TryFindPriorMaterialization(ExpressionSyntax receiver, out string methodName)
    {
        var current = receiver;
        while (current is not null)
        {
            switch (current)
            {
                case ParenthesizedExpressionSyntax paren:
                    current = paren.Expression;
                    continue;

                case AwaitExpressionSyntax awaitExpr:
                    current = awaitExpr.Expression;
                    continue;

                case InvocationExpressionSyntax innerInvocation
                    when innerInvocation.Expression is MemberAccessExpressionSyntax innerMember:
                {
                    var name = innerMember.Name.Identifier.Text;
                    if (MaterializationMethods.Contains(name))
                    {
                        methodName = name;
                        return true;
                    }

                    current = innerMember.Expression;
                    continue;
                }

                default:
                    methodName = string.Empty;
                    return false;
            }
        }

        methodName = string.Empty;
        return false;
    }
}
