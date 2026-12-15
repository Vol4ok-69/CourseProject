using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

/// <summary>
/// CSHARP006: Обнаружение чрезмерной глубины вложенности управляющих конструкций.
/// </summary>
public sealed class CSharp006DeepNestingRule
{
    public const string RuleCode = "CSHARP006";
    public static readonly int DefaultMaxDepth =
        RuleConfigurationCatalog.GetDefaultInt(RuleCode, "maxDepth");

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        int? maxDepth = null,
        string? sourceCode = null)
    {
        var effectiveMaxDepth = maxDepth ?? DefaultMaxDepth;
        if (LineCounter.IsGeneratedFile(filePath, sourceCode))
        {
            return [];
        }

        var findings = new List<AnalyzerFinding>();

        foreach (var node in root.DescendantNodes())
        {
            SyntaxNode? body = node switch
            {
                MethodDeclarationSyntax method => method.Body,
                ConstructorDeclarationSyntax ctor => ctor.Body,
                LocalFunctionStatementSyntax localFunc => localFunc.Body,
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

            var (maxFound, deepestNode) = ComputeMaxDepth(body, currentDepth: 0);
            if (maxFound <= effectiveMaxDepth)
            {
                continue;
            }

            var reportNode = deepestNode ?? node;
            var pos = reportNode.GetLocation().GetLineSpan().StartLinePosition;
            findings.Add(new AnalyzerFinding
            {
                FilePath = filePath,
                LineNumber = pos.Line + 1,
                ColumnNumber = pos.Character + 1,
                Rule = RuleCode,
                Message = $"Метод/конструктор '{name}' имеет глубину вложенности {maxFound} (порог: {effectiveMaxDepth}).",
                Severity = Severity.Warning,
                Recommendation = "Упростите структуру кода с помощью ранних возвратов (guard clauses) или выделения подметодов."
            });
        }

        return findings;
    }

    private static (int MaxDepth, SyntaxNode? DeepestNode) ComputeMaxDepth(SyntaxNode node, int currentDepth)
    {
        var maxDepth = currentDepth;
        SyntaxNode? deepest = currentDepth > 0 ? node : null;

        void Update(int candidateDepth, SyntaxNode? candidateNode)
        {
            if (candidateDepth > maxDepth)
            {
                maxDepth = candidateDepth;
                deepest = candidateNode;
            }
        }

        foreach (var child in node.ChildNodes())
        {
            // Не смешиваем вложенные локальные функции и лямбды с глубиной внешнего метода.
            if (child is LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax)
            {
                continue;
            }

            switch (child)
            {
                case IfStatementSyntax ifStmt:
                    {
                        var nextDepth = currentDepth + 1;
                        Update(nextDepth, ifStmt);

                        var (thenMax, thenNode) = ComputeMaxDepth(ifStmt.Statement, nextDepth);
                        Update(thenMax, thenNode);

                        if (ifStmt.Else is not null)
                        {
                            // Цепочка else if не увеличивает вложенность.
                            if (ifStmt.Else.Statement is IfStatementSyntax)
                            {
                                var (elseIfMax, elseIfNode) = ComputeMaxDepth(ifStmt.Else.Statement, currentDepth);
                                Update(elseIfMax, elseIfNode);
                            }
                            else
                            {
                                var elseDepth = currentDepth + 1;
                                Update(elseDepth, ifStmt.Else.ElseKeyword.Parent ?? ifStmt.Else);
                                var (elseMax, elseNode) = ComputeMaxDepth(ifStmt.Else.Statement, elseDepth);
                                Update(elseMax, elseNode);
                            }
                        }

                        break;
                    }

                case ForStatementSyntax or ForEachStatementSyntax or WhileStatementSyntax or
                     DoStatementSyntax or SwitchStatementSyntax or TryStatementSyntax or LockStatementSyntax:
                    {
                        var nextDepth = currentDepth + 1;
                        Update(nextDepth, child);
                        var (subMax, subNode) = ComputeMaxDepth(child, nextDepth);
                        Update(subMax, subNode);
                        break;
                    }

                default:
                    {
                        var (subMax, subNode) = ComputeMaxDepth(child, currentDepth);
                        Update(subMax, subNode);
                        break;
                    }
            }
        }

        return (maxDepth, deepest);
    }
}
