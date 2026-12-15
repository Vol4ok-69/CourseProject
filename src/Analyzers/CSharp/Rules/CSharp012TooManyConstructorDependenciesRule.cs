using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

/// <summary>
/// CSHARP012: Обнаружение чрезмерного числа зависимостей в конструкторе (включая primary constructors).
/// </summary>
public sealed class CSharp012TooManyConstructorDependenciesRule
{
    public const string RuleCode = "CSHARP012";
    public static readonly int DefaultMaxDependencies =
        RuleConfigurationCatalog.GetDefaultInt(RuleCode, "maxDependencies");

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        int? maxDependencies = null,
        string? sourceCode = null)
    {
        var effectiveMaxDependencies = maxDependencies ?? DefaultMaxDependencies;
        if (LineCounter.IsGeneratedFile(filePath, sourceCode))
        {
            return [];
        }

        var findings = new List<AnalyzerFinding>();

        // Обычные конструкторы
        foreach (var ctor in root.DescendantNodes().OfType<ConstructorDeclarationSyntax>())
        {
            var count = ctor.ParameterList.Parameters.Count;
            if (count <= effectiveMaxDependencies)
            {
                continue;
            }

            var pos = ctor.Identifier.GetLocation().GetLineSpan().StartLinePosition;
            findings.Add(new AnalyzerFinding
            {
                FilePath = filePath,
                LineNumber = pos.Line + 1,
                ColumnNumber = pos.Character + 1,
                Rule = RuleCode,
                Message = $"Конструктор '{ctor.Identifier.Text}' принимает {count} зависимостей (порог: {effectiveMaxDependencies}).",
                Severity = Severity.Warning,
                Recommendation = "Разделите класс на более компактные компоненты с чёткой зоной ответственности (принцип SRP)."
            });
        }

        // Primary constructors у классов и записей
        foreach (var typeDecl in root.DescendantNodes().OfType<TypeDeclarationSyntax>())
        {
            if (typeDecl is not (ClassDeclarationSyntax or RecordDeclarationSyntax))
            {
                continue;
            }

            var parameterList = typeDecl.ParameterList;
            if (parameterList is null || parameterList.Parameters.Count <= effectiveMaxDependencies)
            {
                continue;
            }

            var count = parameterList.Parameters.Count;
            var pos = typeDecl.Identifier.GetLocation().GetLineSpan().StartLinePosition;
            findings.Add(new AnalyzerFinding
            {
                FilePath = filePath,
                LineNumber = pos.Line + 1,
                ColumnNumber = pos.Character + 1,
                Rule = RuleCode,
                Message = $"Primary constructor типа '{typeDecl.Identifier.Text}' принимает {count} зависимостей (порог: {effectiveMaxDependencies}).",
                Severity = Severity.Warning,
                Recommendation = "Разделите класс или запись на более компактные компоненты с меньшим числом зависимостей."
            });
        }

        return findings;
    }
}
