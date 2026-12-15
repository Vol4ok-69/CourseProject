using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.SqlAnalyzer.Rules;

/// <summary>
/// SQL005: Обнаружение синхронных обращений к БД (EF Core) внутри async-методов.
/// </summary>
public sealed class Sql005SyncDbCallInAsyncRule : ISqlRule
{
    public const string RuleCode = "SQL005";

    public static readonly IReadOnlyList<string> DefaultMethodNames =
        RuleConfigurationCatalog.GetDefaultStringArray(RuleCode, "methodNames");

    private static readonly HashSet<string> EfChainMarkers = new(StringComparer.Ordinal)
    {
        "Include",
        "ThenInclude",
        "AsNoTracking",
        "AsTracking",
        "FromSqlRaw",
        "FromSqlInterpolated",
        "Set",
        "IgnoreQueryFilters",
        "AsSplitQuery"
    };

    private static readonly HashSet<string> DbContextIdentifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        "context",
        "_context",
        "dbContext",
        "_dbContext",
        "db",
        "_db",
        "ctx",
        "_ctx"
    };

    public IReadOnlyList<AnalyzerFinding> Analyze(SyntaxNode root, string filePath) =>
        Analyze(root, filePath, DefaultMethodNames);

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        IReadOnlyList<string>? methodNames)
    {
        var targetMethods = new HashSet<string>(
            methodNames is { Count: > 0 }
                ? methodNames.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m.Trim())
                : DefaultMethodNames,
            StringComparer.Ordinal);

        if (targetMethods.Count == 0)
        {
            return [];
        }

        var findings = new List<AnalyzerFinding>();
        var reportedPositions = new HashSet<(int Line, int Column)>();

        foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
            {
                continue;
            }

            var methodName = memberAccess.Name.Identifier.Text;
            if (!targetMethods.Contains(methodName))
            {
                continue;
            }

            if (!IsInsideAsyncContext(invocation))
            {
                continue;
            }

            if (!string.Equals(methodName, "SaveChanges", StringComparison.Ordinal) &&
                !LooksLikeEfCoreQuery(memberAccess.Expression))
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
                Message = $"Синхронный вызов БД '{methodName}()' выполнен внутри асинхронного метода.",
                Severity = Severity.Warning,
                Recommendation = $"Используйте асинхронный аналог '{methodName}Async(...)' с await для предотвращения блокировки потока."
            });
        }

        return findings;
    }

    private static bool IsInsideAsyncContext(SyntaxNode node)
    {
        foreach (var ancestor in node.Ancestors())
        {
            switch (ancestor)
            {
                case AnonymousFunctionExpressionSyntax lambda:
                    return lambda.AsyncKeyword.IsKind(SyntaxKind.AsyncKeyword);
                case LocalFunctionStatementSyntax localFunc:
                    return localFunc.Modifiers.Any(SyntaxKind.AsyncKeyword);
                case MethodDeclarationSyntax method:
                    return method.Modifiers.Any(SyntaxKind.AsyncKeyword);
            }
        }

        return false;
    }

    private static bool LooksLikeEfCoreQuery(ExpressionSyntax expression)
    {
        var current = expression;
        while (current is not null)
        {
            switch (current)
            {
                case InvocationExpressionSyntax inv when inv.Expression is MemberAccessExpressionSyntax ma:
                    if (ma.Name.Identifier.Text is "Local" or "ChangeTracker" or "Entries")
                    {
                        return false;
                    }
                    if (EfChainMarkers.Contains(ma.Name.Identifier.Text))
                    {
                        return true;
                    }
                    current = ma.Expression;
                    break;

                case MemberAccessExpressionSyntax ma:
                    if (ma.Name.Identifier.Text is "Local" or "ChangeTracker" or "Entries")
                    {
                        return false;
                    }
                    if (DbContextIdentifiers.Contains(ma.Expression.ToString()))
                    {
                        return true;
                    }
                    current = ma.Expression;
                    break;

                case IdentifierNameSyntax id:
                    return DbContextIdentifiers.Contains(id.Identifier.Text);

                default:
                    return false;
            }
        }

        return false;
    }
}
