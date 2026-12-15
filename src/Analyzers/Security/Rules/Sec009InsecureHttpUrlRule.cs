using System.Text.RegularExpressions;
using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace NetScope.Analyzers.SecurityAnalyzer.Rules;

/// <summary>
/// SEC009: Обнаружение незашифрованных HTTP-ссылок (http://) вместо HTTPS.
/// </summary>
public sealed class Sec009InsecureHttpUrlRule : ISecurityRule
{
    public const string RuleCode = "SEC009";

    public static readonly IReadOnlyList<string> DefaultAllowedHosts =
    [
        "localhost",
        "127.0.0.1",
        "0.0.0.0",
        "schemas.microsoft.com",
        "www.w3.org",
        "schemas.xmlsoap.org"
    ];

    private static readonly Regex HttpUrlRegex = new(
        @"http://(?<host>[A-Za-z0-9.\-]+)(?::\d+)?",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public IReadOnlyList<AnalyzerFinding> Analyze(SyntaxNode root, string filePath) =>
        Analyze(root, filePath, DefaultAllowedHosts);

    public IReadOnlyList<AnalyzerFinding> Analyze(
        SyntaxNode root,
        string filePath,
        IReadOnlyList<string>? allowedHosts)
    {
        var allowedSet = new HashSet<string>(
            allowedHosts is { Count: > 0 }
                ? allowedHosts.Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => h.Trim())
                : DefaultAllowedHosts,
            StringComparer.OrdinalIgnoreCase);

        var findings = new List<AnalyzerFinding>();
        var reportedPositions = new HashSet<(int Line, int Column)>();

        foreach (var literal in root.DescendantNodes().OfType<LiteralExpressionSyntax>()
                     .Where(l => l.IsKind(SyntaxKind.StringLiteralExpression)))
        {
            CheckText(literal.Token.ValueText, literal, filePath, allowedSet, findings, reportedPositions);
        }

        foreach (var textToken in root.DescendantNodes().OfType<InterpolatedStringTextSyntax>())
        {
            CheckText(textToken.TextToken.ValueText, textToken, filePath, allowedSet, findings, reportedPositions);
        }

        return findings;
    }

    private static void CheckText(
        string text,
        SyntaxNode node,
        string filePath,
        HashSet<string> allowedSet,
        List<AnalyzerFinding> findings,
        HashSet<(int Line, int Column)> reportedPositions)
    {
        if (string.IsNullOrWhiteSpace(text) || !text.Contains("http://", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        foreach (Match match in HttpUrlRegex.Matches(text))
        {
            var host = match.Groups["host"].Value.Trim();
            if (string.IsNullOrEmpty(host) || allowedSet.Contains(host))
            {
                continue;
            }

            var pos = node.GetLocation().GetLineSpan().StartLinePosition;
            var line = pos.Line + 1;
            var column = pos.Character + 1;

            if (!reportedPositions.Add((line, column)))
            {
                continue;
            }

            findings.Add(new AnalyzerFinding
            {
                FilePath = filePath,
                LineNumber = line,
                ColumnNumber = column,
                Rule = RuleCode,
                Message = $"Обнаружен незашифрованный URL протокола HTTP ('http://{host}').",
                Severity = Severity.Warning,
                Recommendation = "Замените http:// на https:// для защиты передаваемых данных от перехвата."
            });
        }
    }
}
