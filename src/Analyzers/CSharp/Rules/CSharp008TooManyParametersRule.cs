using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

/// <summary>
/// CSHARP008: Обнаружение методов (и при необходимости конструкторов) с чрезмерным числом параметров.
/// </summary>
public sealed class CSharp008TooManyParametersRule
{
    public const string RuleCode = "CSHARP008";
    public static readonly int DefaultMaxParameters =
        RuleConfigurationCatalog.GetDefaultInt(RuleCode, "maxParameters");
    public static readonly bool DefaultIgnoreConstructors =
        RuleConfigurationCatalog.GetDefaultBool(RuleCode, "ignoreConstructors");

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        int? maxParameters = null,
        bool? ignoreConstructors = null,
        string? sourceCode = null)
    {
        var effectiveMaxParameters = maxParameters ?? DefaultMaxParameters;
        var effectiveIgnoreConstructors = ignoreConstructors ?? DefaultIgnoreConstructors;
        if (LineCounter.IsGeneratedFile(filePath, sourceCode))
        {
            return [];
        }

        var findings = new List<AnalyzerFinding>();

        foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            var count = method.ParameterList.Parameters.Count;
            if (count <= effectiveMaxParameters)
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
                Message = $"Метод '{method.Identifier.Text}' принимает {count} параметров (порог: {effectiveMaxParameters}).",
                Severity = Severity.Warning,
                Recommendation = "Сгруппируйте связанные параметры в отдельный объект запроса/опций (Parameter Object) или разделите ответственность метода."
            });
        }

        if (!effectiveIgnoreConstructors)
        {
            foreach (var ctor in root.DescendantNodes().OfType<ConstructorDeclarationSyntax>())
            {
                var count = ctor.ParameterList.Parameters.Count;
                if (count <= effectiveMaxParameters)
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
                    Message = $"Конструктор '{ctor.Identifier.Text}' принимает {count} параметров (порог: {effectiveMaxParameters}).",
                    Severity = Severity.Warning,
                    Recommendation = "Уменьшите число параметров конструктора, сгруппировав зависимости или разделив класс по принципу единственной ответственности."
                });
            }
        }

        return findings;
    }
}
