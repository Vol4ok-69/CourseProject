using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

/// <summary>
/// CSHARP013: Выявление асинхронных методов (и методов интерфейсов, возвращающих Task/ValueTask) без CancellationToken.
/// </summary>
public sealed class CSharp013MissingCancellationTokenRule
{
    public const string RuleCode = "CSHARP013";
    public static readonly bool DefaultIgnorePrivateMethods =
        RuleConfigurationCatalog.GetDefaultBool(RuleCode, "ignorePrivateMethods");
    public static readonly bool DefaultIgnoreInterfaces =
        RuleConfigurationCatalog.GetDefaultBool(RuleCode, "ignoreInterfaces");

    private static readonly HashSet<string> IgnoredMethodNames = new(StringComparer.Ordinal)
    {
        "Main",
        "DisposeAsync"
    };

    private static readonly HashSet<string> TestAttributeNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Fact",
        "FactAttribute",
        "Theory",
        "TheoryAttribute",
        "Test",
        "TestAttribute",
        "TestMethod",
        "TestMethodAttribute"
    };

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        bool? ignorePrivateMethods = null,
        bool? ignoreInterfaces = null,
        string? sourceCode = null)
    {
        var effectiveIgnorePrivateMethods = ignorePrivateMethods ?? DefaultIgnorePrivateMethods;
        var effectiveIgnoreInterfaces = ignoreInterfaces ?? DefaultIgnoreInterfaces;

        if (LineCounter.IsGeneratedFile(filePath, sourceCode))
        {
            return [];
        }

        var findings = new List<AnalyzerFinding>();

        foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            var isInterfaceMethod = method.Parent is InterfaceDeclarationSyntax;
            if (isInterfaceMethod && effectiveIgnoreInterfaces)
            {
                continue;
            }

            if (!IsTaskReturningType(method.ReturnType))
            {
                continue;
            }

            if (!isInterfaceMethod && !method.Modifiers.Any(SyntaxKind.AsyncKeyword))
            {
                continue;
            }

            if (method.Modifiers.Any(SyntaxKind.OverrideKeyword))
            {
                continue;
            }

            if (IgnoredMethodNames.Contains(method.Identifier.Text))
            {
                continue;
            }

            if (HasTestAttribute(method))
            {
                continue;
            }

            if (!isInterfaceMethod && effectiveIgnorePrivateMethods && IsPrivateMethod(method))
            {
                continue;
            }

            if (HasCancellationTokenParameter(method.ParameterList))
            {
                continue;
            }

            var pos = method.Identifier.GetLocation().GetLineSpan().StartLinePosition;
            findings.Add(new AnalyzerFinding
            {
                FilePath = filePath,
                LineNumber = pos.Line + 1,
                ColumnNumber = pos.Character + 1,
                Rule = RuleCode,
                Message = $"Асинхронный метод '{method.Identifier.Text}' не принимает параметр CancellationToken.",
                Severity = Severity.Info,
                Recommendation = "Добавьте параметр CancellationToken cancellationToken = default для корректной поддержки отмены асинхронных операций."
            });
        }

        return findings;
    }

    private static bool IsTaskReturningType(TypeSyntax returnType)
    {
        var typeName = returnType switch
        {
            IdentifierNameSyntax id => id.Identifier.Text,
            GenericNameSyntax generic => generic.Identifier.Text,
            QualifiedNameSyntax qualified => qualified.Right.Identifier.Text,
            _ => string.Empty
        };

        return typeName is "Task" or "ValueTask";
    }

    private static bool HasCancellationTokenParameter(ParameterListSyntax? parameterList)
    {
        if (parameterList is null)
        {
            return false;
        }

        foreach (var parameter in parameterList.Parameters)
        {
            var typeName = parameter.Type?.ToString().Trim();
            if (string.IsNullOrEmpty(typeName))
            {
                continue;
            }

            if (typeName.Equals("CancellationToken", StringComparison.Ordinal) ||
                typeName.EndsWith(".CancellationToken", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsPrivateMethod(MethodDeclarationSyntax method)
    {
        if (method.Modifiers.Any(SyntaxKind.PrivateKeyword))
        {
            return true;
        }

        var hasExplicitAccess = method.Modifiers.Any(m =>
            m.IsKind(SyntaxKind.PublicKeyword) ||
            m.IsKind(SyntaxKind.ProtectedKeyword) ||
            m.IsKind(SyntaxKind.InternalKeyword));

        // В C# методы класса/структуры без явного модификатора доступа являются private.
        return !hasExplicitAccess && method.ExplicitInterfaceSpecifier is null;
    }

    private static bool HasTestAttribute(MethodDeclarationSyntax method)
    {
        foreach (var list in method.AttributeLists)
        {
            foreach (var attr in list.Attributes)
            {
                var name = attr.Name.ToString();
                var lastDot = name.LastIndexOf('.');
                var simpleName = lastDot >= 0 ? name[(lastDot + 1)..] : name;
                if (TestAttributeNames.Contains(simpleName))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
