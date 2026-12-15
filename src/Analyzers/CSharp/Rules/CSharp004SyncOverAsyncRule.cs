using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

/// <summary>
/// CSHARP004: Обнаружение блокирующих вызовов .Result, .Wait() и .GetAwaiter().GetResult().
/// </summary>
public sealed class CSharp004SyncOverAsyncRule
{
    public const string RuleCode = "CSHARP004";
    public static readonly bool DefaultOnlyInsideAsyncMethods =
        RuleConfigurationCatalog.GetDefaultBool(RuleCode, "onlyInsideAsyncMethods");
    public static readonly bool DefaultAllowInMain =
        RuleConfigurationCatalog.GetDefaultBool(RuleCode, "allowInMain");

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        bool? onlyInsideAsyncMethods = null,
        bool? allowInMain = null,
        string? sourceCode = null)
    {
        var effectiveOnlyInsideAsyncMethods = onlyInsideAsyncMethods ?? DefaultOnlyInsideAsyncMethods;
        var effectiveAllowInMain = allowInMain ?? DefaultAllowInMain;
        if (LineCounter.IsGeneratedFile(filePath, sourceCode))
        {
            return [];
        }

        var findings = new List<AnalyzerFinding>();
        var reportedPositions = new HashSet<(int Line, int Column)>();

        foreach (var node in root.DescendantNodes())
        {
            if (node is MemberAccessExpressionSyntax memberAccess &&
                memberAccess.Name.Identifier.Text == "Result" &&
                node.Parent is not InvocationExpressionSyntax)
            {
                TryReport(memberAccess, ".Result", findings, reportedPositions, effectiveOnlyInsideAsyncMethods, effectiveAllowInMain, filePath);
                continue;
            }

            if (node is InvocationExpressionSyntax invocation &&
                invocation.Expression is MemberAccessExpressionSyntax invokedMember)
            {
                var methodName = invokedMember.Name.Identifier.Text;

                if (methodName == "Wait")
                {
                    TryReport(invocation, ".Wait()", findings, reportedPositions, effectiveOnlyInsideAsyncMethods, effectiveAllowInMain, filePath);
                }
                else if (methodName == "GetResult" &&
                         invokedMember.Expression is InvocationExpressionSyntax innerInvocation &&
                         innerInvocation.Expression is MemberAccessExpressionSyntax innerMember &&
                         innerMember.Name.Identifier.Text == "GetAwaiter")
                {
                    TryReport(invocation, ".GetAwaiter().GetResult()", findings, reportedPositions, effectiveOnlyInsideAsyncMethods, effectiveAllowInMain, filePath);
                }
            }
        }

        return findings;
    }

    private static void TryReport(
        SyntaxNode target,
        string callPattern,
        List<AnalyzerFinding> findings,
        HashSet<(int Line, int Column)> reportedPositions,
        bool onlyInsideAsyncMethods,
        bool allowInMain,
        string filePath)
    {
        if (allowInMain && IsInsideMainOrTopLevel(target))
        {
            return;
        }

        if (onlyInsideAsyncMethods && !IsInsideAsyncContext(target))
        {
            return;
        }

        var pos = target.GetLocation().GetLineSpan().StartLinePosition;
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
            Message = $"Обнаружен блокирующий вызов '{callPattern}' (sync-over-async).",
            Severity = Severity.Warning,
            Recommendation = "Используйте неблокирующий await вместо синхронного ожидания задачи, чтобы избежать deadlock и истощения ThreadPool."
        });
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

    private static bool IsInsideMainOrTopLevel(SyntaxNode node)
    {
        foreach (var ancestor in node.Ancestors())
        {
            switch (ancestor)
            {
                case MethodDeclarationSyntax method when method.Identifier.Text == "Main":
                    return true;
                case MethodDeclarationSyntax:
                    return false;
                case GlobalStatementSyntax:
                    return true;
            }
        }

        return false;
    }
}
