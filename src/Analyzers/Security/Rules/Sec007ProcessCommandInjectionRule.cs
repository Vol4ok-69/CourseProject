using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.SecurityAnalyzer.Rules;

/// <summary>
/// SEC007: Обнаружение потенциальной инъекции команд ОС при запуске процессов (Process.Start / ProcessStartInfo).
/// </summary>
public sealed class Sec007ProcessCommandInjectionRule : ISecurityRule
{
    public const string RuleCode = "SEC007";
    public static readonly bool DefaultIgnoreConstantFileName =
        RuleConfigurationCatalog.GetDefaultBool(RuleCode, "ignoreConstantFileName");

    private static readonly HashSet<string> ShellNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "cmd",
        "cmd.exe",
        "powershell",
        "powershell.exe",
        "pwsh",
        "pwsh.exe",
        "bash",
        "sh"
    };

    public IReadOnlyList<AnalyzerFinding> Analyze(SyntaxNode root, string filePath) =>
        Analyze(root, filePath, DefaultIgnoreConstantFileName);

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        bool? ignoreConstantFileName = null)
    {
        var effectiveIgnoreConstantFileName = ignoreConstantFileName ?? DefaultIgnoreConstantFileName;
        var findings = new List<AnalyzerFinding>();
        var reportedPositions = new HashSet<(int Line, int Column)>();

        // 1. Process.Start(...)
        foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess ||
                memberAccess.Name.Identifier.Text != "Start" ||
                !IsProcessTypeOrInstance(memberAccess.Expression))
            {
                continue;
            }

            var args = invocation.ArgumentList.Arguments;
            if (args.Count == 0)
            {
                continue;
            }

            var fileNameExpr = args[0].Expression;
            if (args.Count == 1 && IsProcessStartInfoArgument(fileNameExpr, invocation))
            {
                continue;
            }

            if (IsDynamicExpression(fileNameExpr, invocation))
            {
                Report(findings, reportedPositions, invocation, filePath,
                    "Обнаружена передача динамического пути/команды в Process.Start.");
                continue;
            }

            if (args.Count >= 2 && IsDynamicExpression(args[1].Expression, invocation))
            {
                if (ShouldIgnoreDynamicArguments(fileNameExpr, effectiveIgnoreConstantFileName))
                {
                    continue;
                }

                Report(findings, reportedPositions, invocation, filePath,
                    "Обнаружена передача динамических аргументов в Process.Start.");
            }
        }

        // 2. new ProcessStartInfo(...) + object initializer
        foreach (var creation in root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
        {
            if (!IsProcessStartInfoType(creation.Type))
            {
                continue;
            }

            ExpressionSyntax? fileNameExpr = null;
            ExpressionSyntax? argumentsExpr = null;

            var ctorArgs = creation.ArgumentList?.Arguments;
            if (ctorArgs is { Count: >= 1 })
            {
                fileNameExpr = ctorArgs.Value[0].Expression;
            }
            if (ctorArgs is { Count: >= 2 })
            {
                argumentsExpr = ctorArgs.Value[1].Expression;
            }

            if (creation.Initializer is not null)
            {
                foreach (var expr in creation.Initializer.Expressions.OfType<AssignmentExpressionSyntax>())
                {
                    var leftName = expr.Left.ToString();
                    if (leftName == "FileName")
                    {
                        fileNameExpr = expr.Right;
                    }
                    else if (leftName == "Arguments")
                    {
                        argumentsExpr = expr.Right;
                    }
                }
            }

            if (fileNameExpr is not null && IsDynamicExpression(fileNameExpr, creation))
            {
                Report(findings, reportedPositions, creation, filePath,
                    "Обнаружена передача динамического FileName в ProcessStartInfo.");
            }
            else if (argumentsExpr is not null && IsDynamicExpression(argumentsExpr, creation))
            {
                if (fileNameExpr is not null && ShouldIgnoreDynamicArguments(fileNameExpr, effectiveIgnoreConstantFileName))
                {
                    continue;
                }

                Report(findings, reportedPositions, creation, filePath,
                    "Обнаружена передача динамических Arguments в ProcessStartInfo.");
            }
        }

        // 3. Присваивания .FileName = ... / .Arguments = ...
        foreach (var assignment in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            if (assignment.Parent is InitializerExpressionSyntax)
            {
                continue;
            }

            if (assignment.Left is MemberAccessExpressionSyntax memberAccess)
            {
                var propName = memberAccess.Name.Identifier.Text;
                if (propName is "FileName" or "Arguments" &&
                    LooksLikeProcessStartInfo(memberAccess.Expression) &&
                    IsDynamicExpression(assignment.Right, assignment))
                {
                    Report(findings, reportedPositions, assignment, filePath,
                        $"Обнаружено присваивание динамического значения свойству '{propName}' запускаемого процесса.");
                }
            }
        }

        return findings;
    }

    private static bool IsProcessTypeOrInstance(ExpressionSyntax expression)
    {
        var text = expression.ToString();
        return text.Equals("Process", StringComparison.Ordinal) ||
               text.EndsWith(".Process", StringComparison.Ordinal);
    }

    private static bool IsProcessStartInfoType(TypeSyntax typeSyntax)
    {
        var text = typeSyntax.ToString();
        return text.Equals("ProcessStartInfo", StringComparison.Ordinal) ||
               text.EndsWith(".ProcessStartInfo", StringComparison.Ordinal);
    }

    private static bool LooksLikeProcessStartInfo(ExpressionSyntax expression)
    {
        var text = expression.ToString();
        return text.Contains("StartInfo", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("psi", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsProcessStartInfoArgument(ExpressionSyntax expression, SyntaxNode contextNode)
    {
        if (expression is ObjectCreationExpressionSyntax creation)
        {
            return IsProcessStartInfoType(creation.Type);
        }

        if (expression is not IdentifierNameSyntax identifier)
        {
            return false;
        }

        if (LooksLikeProcessStartInfo(identifier))
        {
            return true;
        }

        var name = identifier.Identifier.Text;
        var scope = contextNode.Ancestors().FirstOrDefault(n =>
            n is BaseMethodDeclarationSyntax
                or LocalFunctionStatementSyntax
                or AccessorDeclarationSyntax
                or AnonymousFunctionExpressionSyntax);

        if (scope is null)
        {
            return false;
        }

        var parameters = scope switch
        {
            BaseMethodDeclarationSyntax method => method.ParameterList.Parameters,
            LocalFunctionStatementSyntax localFunc => localFunc.ParameterList.Parameters,
            _ => default
        };

        if (parameters.Any(p => p.Identifier.Text == name && p.Type is not null && IsProcessStartInfoType(p.Type)))
        {
            return true;
        }

        foreach (var declarator in scope.DescendantNodes().OfType<VariableDeclaratorSyntax>())
        {
            if (declarator.Identifier.Text != name || declarator.SpanStart >= identifier.SpanStart)
            {
                continue;
            }

            if (declarator.Parent is VariableDeclarationSyntax declaration)
            {
                if (IsProcessStartInfoType(declaration.Type))
                {
                    return true;
                }

                if (declaration.Type.IsVar &&
                    declarator.Initializer?.Value is ObjectCreationExpressionSyntax initCreation &&
                    IsProcessStartInfoType(initCreation.Type))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool ShouldIgnoreDynamicArguments(ExpressionSyntax fileNameExpr, bool ignoreConstantFileName)
    {
        if (!ignoreConstantFileName)
        {
            return false;
        }

        var constantFileName = TryExtractConstantString(fileNameExpr);
        if (constantFileName is null)
        {
            return false;
        }

        var fileNameOnly = Path.GetFileName(constantFileName.Trim());
        return !ShellNames.Contains(fileNameOnly);
    }

    private static bool IsDynamicExpression(ExpressionSyntax expression, SyntaxNode contextNode) =>
        TryExtractConstantString(expression, contextNode) is null;

    private static string? TryExtractConstantString(ExpressionSyntax expression, SyntaxNode? contextNode = null)
    {
        switch (expression)
        {
            case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
                return literal.Token.ValueText;

            case InterpolatedStringExpressionSyntax interpolated
                when !interpolated.Contents.OfType<InterpolationSyntax>().Any():
                return string.Concat(interpolated.Contents.OfType<InterpolatedStringTextSyntax>().Select(t => t.TextToken.ValueText));

            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
                var left = TryExtractConstantString(binary.Left, contextNode);
                var right = TryExtractConstantString(binary.Right, contextNode);
                return left is not null && right is not null ? left + right : null;

            case ParenthesizedExpressionSyntax paren:
                return TryExtractConstantString(paren.Expression, contextNode);

            default:
                return null;
        }
    }

    private static void Report(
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
            Severity = Severity.Error,
            Recommendation = "Избегайте передачи пользовательского ввода в команды оболочки. Используйте ArgumentList или строгие белые списки команд и параметров."
        });
    }
}
