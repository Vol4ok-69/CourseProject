using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

/// <summary>
/// CSHARP003: Обнаружение методов и локальных функций с сигнатурой async void.
/// </summary>
public sealed class CSharp003AsyncVoidRule
{
    public const string RuleCode = "CSHARP003";
    public static readonly bool DefaultIgnoreEventHandlers =
        RuleConfigurationCatalog.GetDefaultBool(RuleCode, "ignoreEventHandlers");

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        bool? ignoreEventHandlers = null,
        string? sourceCode = null)
    {
        var effectiveIgnoreEventHandlers = ignoreEventHandlers ?? DefaultIgnoreEventHandlers;
        if (LineCounter.IsGeneratedFile(filePath, sourceCode))
        {
            return [];
        }

        var findings = new List<AnalyzerFinding>();

        foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            if (!method.Modifiers.Any(SyntaxKind.AsyncKeyword) || !IsVoidType(method.ReturnType))
            {
                continue;
            }

            if (effectiveIgnoreEventHandlers && IsEventHandlerSignature(method.ParameterList))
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
                Message = $"Метод '{method.Identifier.Text}' объявлен как async void.",
                Severity = Severity.Warning,
                Recommendation = "Замените возвращаемый тип async void на async Task (кроме обработчиков событий)."
            });
        }

        foreach (var localFunc in root.DescendantNodes().OfType<LocalFunctionStatementSyntax>())
        {
            if (!localFunc.Modifiers.Any(SyntaxKind.AsyncKeyword) || !IsVoidType(localFunc.ReturnType))
            {
                continue;
            }

            if (effectiveIgnoreEventHandlers && IsEventHandlerSignature(localFunc.ParameterList))
            {
                continue;
            }

            var pos = localFunc.Identifier.GetLocation().GetLineSpan().StartLinePosition;
            findings.Add(new AnalyzerFinding
            {
                FilePath = filePath,
                LineNumber = pos.Line + 1,
                ColumnNumber = pos.Character + 1,
                Rule = RuleCode,
                Message = $"Локальная функция '{localFunc.Identifier.Text}' объявлена как async void.",
                Severity = Severity.Warning,
                Recommendation = "Замените возвращаемый тип async void на async Task."
            });
        }

        return findings;
    }

    private static bool IsVoidType(TypeSyntax returnType) =>
        returnType is PredefinedTypeSyntax predefined && predefined.Keyword.IsKind(SyntaxKind.VoidKeyword);

    private static bool IsEventHandlerSignature(ParameterListSyntax? parameterList)
    {
        if (parameterList is null || parameterList.Parameters.Count != 2)
        {
            return false;
        }

        var firstType = parameterList.Parameters[0].Type?.ToString().Trim();
        var secondType = parameterList.Parameters[1].Type?.ToString().Trim();

        if (firstType is not ("object" or "object?" or "System.Object" or "System.Object?"))
        {
            return false;
        }

        if (string.IsNullOrEmpty(secondType))
        {
            return false;
        }

        var cleanSecond = secondType.TrimEnd('?');
        return cleanSecond.Equals("EventArgs", StringComparison.Ordinal) ||
               cleanSecond.EndsWith("EventArgs", StringComparison.Ordinal);
    }
}
