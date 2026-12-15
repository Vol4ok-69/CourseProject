using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

/// <summary>
/// CSHARP011: Предложение упрощения инициализации коллекций (collection expressions [] в C# 12+).
/// AST-аналог IDE0028 / IDE0300 с исключением случаев с неявной типизацией var.
/// </summary>
public sealed class CSharp011CollectionInitializationRule
{
    public const string RuleCode = "CSHARP011";
    public static readonly int DefaultTargetCSharpVersion =
        RuleConfigurationCatalog.GetDefaultInt(RuleCode, "targetCSharpVersion");

    private static readonly HashSet<string> SimplifiableCollections = new(StringComparer.Ordinal)
    {
        "List",
        "HashSet",
        "Dictionary"
    };

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        int? targetCSharpVersion = null,
        string? sourceCode = null)
    {
        var effectiveTargetCSharpVersion = targetCSharpVersion ?? DefaultTargetCSharpVersion;
        if (effectiveTargetCSharpVersion < 12 || LineCounter.IsGeneratedFile(filePath, sourceCode))
        {
            return [];
        }

        var findings = new List<AnalyzerFinding>();

        foreach (var node in root.DescendantNodes())
        {
            // 1. Array.Empty<T>() -> []
            if (node is InvocationExpressionSyntax invocation &&
                IsArrayEmptyCall(invocation) &&
                HasExplicitTargetType(invocation))
            {
                AddFinding(findings, invocation, filePath, "IDE0300",
                    "Вызов Array.Empty<T>() можно упростить до выражения коллекции [].");
                continue;
            }

            // 2. new T[0] / new T[] { ... } -> [] / [...]
            if (node is ArrayCreationExpressionSyntax arrayCreation &&
                HasExplicitTargetType(arrayCreation) &&
                (IsEmptyArrayCreation(arrayCreation) || arrayCreation.Initializer is not null))
            {
                AddFinding(findings, arrayCreation, filePath, "IDE0300",
                    "Создание массива можно упростить до выражения коллекции ([] / [...]).");
                continue;
            }

            // 3. new List<T>(), new HashSet<T>(), new Dictionary<K, V>() -> []
            if (node is ObjectCreationExpressionSyntax objectCreation &&
                IsSimplifiableCollection(objectCreation.Type) &&
                HasExplicitTargetType(objectCreation))
            {
                var isEmpty = (objectCreation.ArgumentList is null || objectCreation.ArgumentList.Arguments.Count == 0) &&
                              (objectCreation.Initializer is null || objectCreation.Initializer.Expressions.Count == 0);
                var isListOrHashSetWithInit = objectCreation.Initializer is not null &&
                                              !IsDictionaryType(objectCreation.Type) &&
                                              (objectCreation.ArgumentList is null || objectCreation.ArgumentList.Arguments.Count == 0);

                if (isEmpty || isListOrHashSetWithInit)
                {
                    AddFinding(findings, objectCreation, filePath, "IDE0028",
                        $"Инициализацию коллекции '{objectCreation.Type}' можно упростить до выражения коллекции ([] / [...]).");
                }
            }
        }

        return findings;
    }

    private static bool IsArrayEmptyCall(InvocationExpressionSyntax invocation) =>
        invocation.Expression is MemberAccessExpressionSyntax member &&
        member.Expression is IdentifierNameSyntax { Identifier.Text: "Array" } &&
        member.Name is GenericNameSyntax { Identifier.Text: "Empty" };

    private static bool IsEmptyArrayCreation(ArrayCreationExpressionSyntax arrayCreation)
    {
        if (arrayCreation.Type.RankSpecifiers.Count != 1)
        {
            return false;
        }

        var sizes = arrayCreation.Type.RankSpecifiers[0].Sizes;
        return sizes.Count == 1 && sizes[0] is LiteralExpressionSyntax { Token.ValueText: "0" };
    }

    private static bool IsSimplifiableCollection(TypeSyntax typeSyntax)
    {
        var name = GetSimpleTypeName(typeSyntax);
        return name is not null && SimplifiableCollections.Contains(name);
    }

    private static bool IsDictionaryType(TypeSyntax typeSyntax) =>
        GetSimpleTypeName(typeSyntax) == "Dictionary";

    private static string? GetSimpleTypeName(TypeSyntax typeSyntax) => typeSyntax switch
    {
        GenericNameSyntax generic => generic.Identifier.Text,
        QualifiedNameSyntax qualified => GetSimpleTypeName(qualified.Right),
        _ => null
    };

    private static bool HasExplicitTargetType(ExpressionSyntax expression)
    {
        var parent = expression.Parent;

        // Инициализатор переменной: исключаем `var x = ...`
        if (parent is EqualsValueClauseSyntax equals)
        {
            switch (equals.Parent)
            {
                case VariableDeclaratorSyntax declarator when declarator.Parent is VariableDeclarationSyntax varDecl:
                    return !varDecl.Type.IsVar;
                case PropertyDeclarationSyntax:
                case ParameterSyntax:
                    return true;
                default:
                    return false;
            }
        }

        return parent is ReturnStatementSyntax or ArrowExpressionClauseSyntax or AssignmentExpressionSyntax;
    }

    private static void AddFinding(
        List<AnalyzerFinding> findings,
        SyntaxNode node,
        string filePath,
        string diagnosticCode,
        string message)
    {
        var pos = node.GetLocation().GetLineSpan().StartLinePosition;
        findings.Add(new AnalyzerFinding
        {
            FilePath = filePath,
            LineNumber = pos.Line + 1,
            ColumnNumber = pos.Character + 1,
            DiagnosticCode = diagnosticCode,
            Rule = RuleCode,
            Message = message,
            Severity = Severity.Info,
            Recommendation = "Используйте синтаксис выражений коллекций C# 12 ([] или [..items]) для повышения читаемости."
        });
    }
}
