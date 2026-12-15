using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

/// <summary>
/// CSHARP007: Выявление методов с высокой цикломатической сложностью.
/// </summary>
public sealed class CSharp007CyclomaticComplexityRule
{
    public const string RuleCode = "CSHARP007";
    public static readonly int DefaultMaxComplexity =
        RuleConfigurationCatalog.GetDefaultInt(RuleCode, "maxComplexity");

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        int? maxComplexity = null,
        string? sourceCode = null)
    {
        var effectiveMaxComplexity = maxComplexity ?? DefaultMaxComplexity;
        if (LineCounter.IsGeneratedFile(filePath, sourceCode))
        {
            return [];
        }

        var findings = new List<AnalyzerFinding>();

        foreach (var node in root.DescendantNodes())
        {
            SyntaxNode? body = node switch
            {
                MethodDeclarationSyntax method => (SyntaxNode?)method.Body ?? method.ExpressionBody,
                ConstructorDeclarationSyntax ctor => (SyntaxNode?)ctor.Body ?? ctor.ExpressionBody,
                LocalFunctionStatementSyntax localFunc => (SyntaxNode?)localFunc.Body ?? localFunc.ExpressionBody,
                _ => null
            };

            if (body is null)
            {
                continue;
            }

            var name = node switch
            {
                MethodDeclarationSyntax method => method.Identifier.Text,
                ConstructorDeclarationSyntax ctor => ctor.Identifier.Text,
                LocalFunctionStatementSyntax localFunc => localFunc.Identifier.Text,
                _ => string.Empty
            };

            var complexity = 1 + CountDecisionPoints(body);
            if (complexity <= effectiveMaxComplexity)
            {
                continue;
            }

            var pos = (node switch
            {
                MethodDeclarationSyntax m => m.Identifier.GetLocation(),
                ConstructorDeclarationSyntax c => c.Identifier.GetLocation(),
                LocalFunctionStatementSyntax l => l.Identifier.GetLocation(),
                _ => node.GetLocation()
            }).GetLineSpan().StartLinePosition;

            findings.Add(new AnalyzerFinding
            {
                FilePath = filePath,
                LineNumber = pos.Line + 1,
                ColumnNumber = pos.Character + 1,
                Rule = RuleCode,
                Message = $"Метод/конструктор '{name}' имеет цикломатическую сложность {complexity} (порог: {effectiveMaxComplexity}).",
                Severity = Severity.Warning,
                Recommendation = "Разбейте метод на более простые функции, чтобы снизить количество ветвлений и упростить тестирование."
            });
        }

        return findings;
    }

    private static int CountDecisionPoints(SyntaxNode root)
    {
        var count = 0;

        foreach (var child in root.ChildNodes())
        {
            // Не суммируем вложенные локальные функции и лямбды во внешний метод.
            if (child is LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax)
            {
                continue;
            }

            switch (child)
            {
                case IfStatementSyntax:
                case ForStatementSyntax:
                case ForEachStatementSyntax:
                case WhileStatementSyntax:
                case DoStatementSyntax:
                case CatchClauseSyntax:
                case ConditionalExpressionSyntax:
                    count++;
                    break;

                case CaseSwitchLabelSyntax:
                case CasePatternSwitchLabelSyntax:
                    count++;
                    break;

                case SwitchExpressionArmSyntax arm when arm.Pattern is not DiscardPatternSyntax:
                    count++;
                    break;

                case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalAndExpression) ||
                                                      binary.IsKind(SyntaxKind.LogicalOrExpression) ||
                                                      binary.IsKind(SyntaxKind.CoalesceExpression):
                    count++;
                    break;

                case AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.CoalesceAssignmentExpression):
                    count++;
                    break;
            }

            count += CountDecisionPoints(child);
        }

        return count;
    }
}
