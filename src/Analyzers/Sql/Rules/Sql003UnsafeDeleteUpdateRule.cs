using System.Text;
using System.Text.RegularExpressions;
using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.SqlAnalyzer.Rules;

/// <summary>
/// SQL003: Обнаружение небезопасных SQL-команд DELETE/UPDATE без WHERE (и TRUNCATE TABLE).
/// </summary>
public sealed class Sql003UnsafeDeleteUpdateRule : ISqlRule
{
    public const string RuleCode = "SQL003";
    public static readonly bool DefaultAllowTruncate =
        RuleConfigurationCatalog.GetDefaultBool(RuleCode, "allowTruncate");

    private static readonly HashSet<string> TargetMethodNames = new(StringComparer.Ordinal)
    {
        "ExecuteSqlRaw",
        "ExecuteSqlRawAsync",
        "ExecuteSqlInterpolated",
        "ExecuteSqlInterpolatedAsync",
        "ExecuteSql",
        "ExecuteSqlAsync"
    };

    private static readonly Regex DeleteFromRegex = new(@"\bDELETE\s+FROM\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex UpdateSetRegex = new(@"\bUPDATE\s+\S+\s+SET\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex WhereClauseRegex = new(@"\bWHERE\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex TruncateTableRegex = new(@"\bTRUNCATE\s+TABLE\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public IReadOnlyList<AnalyzerFinding> Analyze(SyntaxNode root, string filePath) =>
        Analyze(root, filePath, DefaultAllowTruncate);

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        bool? allowTruncate = null)
    {
        var effectiveAllowTruncate = allowTruncate ?? DefaultAllowTruncate;
        var findings = new List<AnalyzerFinding>();
        var reportedPositions = new HashSet<(int Line, int Column)>();

        // 1. Вызовы ExecuteSql*
        foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                TargetMethodNames.Contains(memberAccess.Name.Identifier.Text) &&
                invocation.ArgumentList.Arguments.Count > 0)
            {
                InspectExpression(invocation.ArgumentList.Arguments[0].Expression, invocation, filePath, effectiveAllowTruncate, findings, reportedPositions);
            }
        }

        // 2. Конструкторы *Command(sql, ...)
        foreach (var creation in root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
        {
            var typeName = creation.Type.ToString();
            if (typeName.EndsWith("Command", StringComparison.Ordinal) &&
                creation.ArgumentList is { Arguments.Count: > 0 })
            {
                InspectExpression(creation.ArgumentList.Arguments[0].Expression, creation, filePath, effectiveAllowTruncate, findings, reportedPositions);
            }
        }

        // 3. Присваивания .CommandText = ...
        foreach (var assignment in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            if (assignment.Left is MemberAccessExpressionSyntax memberAccess &&
                memberAccess.Name.Identifier.Text == "CommandText")
            {
                InspectExpression(assignment.Right, assignment, filePath, effectiveAllowTruncate, findings, reportedPositions);
            }
        }

        return findings;
    }

    private static void InspectExpression(
        ExpressionSyntax sqlExpression,
        SyntaxNode reportNode,
        string filePath,
        bool allowTruncate,
        List<AnalyzerFinding> findings,
        HashSet<(int Line, int Column)> reportedPositions)
    {
        var sql = ExtractSqlText(sqlExpression);
        if (string.IsNullOrWhiteSpace(sql))
        {
            return;
        }

        // Убираем комментарии и строковые литералы внутри SQL
        var cleaned = Regex.Replace(sql, @"/\*[\s\S]*?\*/", " ");
        cleaned = Regex.Replace(cleaned, @"--[^\r\n]*", " ");
        cleaned = Regex.Replace(cleaned, @"'([^']|'')*'", "'_STR_'");

        if (!allowTruncate && TruncateTableRegex.IsMatch(cleaned))
        {
            Report(findings, reportedPositions, reportNode, filePath,
                "Обнаружена потенциально разрушительная SQL-команда 'TRUNCATE TABLE'.");
            return;
        }

        var isDelete = DeleteFromRegex.IsMatch(cleaned);
        var isUpdate = UpdateSetRegex.IsMatch(cleaned);

        if ((isDelete || isUpdate) && !WhereClauseRegex.IsMatch(cleaned))
        {
            var kind = isDelete ? "DELETE FROM" : "UPDATE ... SET";
            Report(findings, reportedPositions, reportNode, filePath,
                $"Обнаружена SQL-команда '{kind}' без предложения WHERE.");
        }
    }

    private static string? ExtractSqlText(ExpressionSyntax expression)
    {
        switch (expression)
        {
            case LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression):
                return literal.Token.ValueText;

            case InterpolatedStringExpressionSyntax interpolated:
                var sb = new StringBuilder();
                foreach (var content in interpolated.Contents)
                {
                    if (content is InterpolatedStringTextSyntax text)
                    {
                        sb.Append(text.TextToken.ValueText);
                    }
                    else
                    {
                        sb.Append(" _PARAM_ ");
                    }
                }
                return sb.ToString();

            case BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AddExpression):
                var left = ExtractSqlText(binary.Left);
                var right = ExtractSqlText(binary.Right);
                return left is not null || right is not null ? $"{left ?? " _EXPR_ "} {right ?? " _EXPR_ "}" : null;

            case ParenthesizedExpressionSyntax paren:
                return ExtractSqlText(paren.Expression);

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
            Severity = Severity.Critical,
            Recommendation = "Добавьте явное условие WHERE для ограничения затрагиваемых строк и избегайте массового удаления/обновления без фильтрации."
        });
    }
}
