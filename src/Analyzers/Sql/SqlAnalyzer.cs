using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis.CSharp;
using NetScope.Analyzers.SqlAnalyzer.Rules;

namespace NetScope.Analyzers.SqlAnalyzer;

public sealed class SqlAnalyzer : IAnalyzer
{
    private static readonly HashSet<string> IgnoredDirectoryNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        ".vs",
        ".idea",
        ".vscode",
        "bin",
        "obj",
        "packages",
        "node_modules",
        "TestResults",
        "artifacts"
    };

    private readonly Sql001UnsafeQueryRule _sql001Rule = new();
    private readonly Sql002SelectStarRule _sql002Rule = new();
    private readonly Sql003UnsafeDeleteUpdateRule _sql003Rule = new();
    private readonly Sql004PrematureMaterializationRule _sql004Rule = new();
    private readonly Sql005SyncDbCallInAsyncRule _sql005Rule = new();
    private readonly Sql006SaveChangesInLoopRule _sql006Rule = new();

    public AnalyzerType Type => AnalyzerType.Sql;

    public async Task<IReadOnlyList<AnalyzerFinding>> AnalyzeAsync(
        AnalyzerContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(context.RepositoryPath))
        {
            throw new ArgumentException("Repository path must not be empty.", nameof(context));
        }

        var repositoryPath = Path.GetFullPath(context.RepositoryPath);

        if (!Directory.Exists(repositoryPath))
        {
            throw new DirectoryNotFoundException($"Repository path not found: {repositoryPath}");
        }

        var check001 = !context.IsRuleDisabled(Sql001UnsafeQueryRule.RuleCode);
        var check002 = !context.IsRuleDisabled(Sql002SelectStarRule.RuleCode);
        var check003 = !context.IsRuleDisabled(Sql003UnsafeDeleteUpdateRule.RuleCode);
        var check004 = !context.IsRuleDisabled(Sql004PrematureMaterializationRule.RuleCode);
        var check005 = !context.IsRuleDisabled(Sql005SyncDbCallInAsyncRule.RuleCode);
        var check006 = !context.IsRuleDisabled(Sql006SaveChangesInLoopRule.RuleCode);

        if (!check001 && !check002 && !check003 && !check004 && !check005 && !check006)
        {
            return [];
        }

        var allowTruncate = context.GetBoolSetting(
            Sql003UnsafeDeleteUpdateRule.RuleCode,
            "allowTruncate",
            Sql003UnsafeDeleteUpdateRule.DefaultAllowTruncate);
        var syncDbMethodNames = context.GetStringArraySetting(
            Sql005SyncDbCallInAsyncRule.RuleCode,
            "methodNames");

        var findings = new List<AnalyzerFinding>();

        foreach (var file in EnumerateSourceFiles(repositoryPath, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var sourceCode = await File.ReadAllTextAsync(file, cancellationToken);
            var relativePath = Path.GetRelativePath(repositoryPath, file);

            try
            {
                var tree = CSharpSyntaxTree.ParseText(sourceCode, cancellationToken: cancellationToken);
                var root = await tree.GetRootAsync(cancellationToken);

                if (check001)
                {
                    findings.AddRange(_sql001Rule.Analyze(root, relativePath));
                }

                if (check002)
                {
                    findings.AddRange(_sql002Rule.Analyze(root, relativePath));
                }

                if (check003)
                {
                    findings.AddRange(_sql003Rule.Analyze(root, relativePath, allowTruncate));
                }

                if (check004)
                {
                    findings.AddRange(_sql004Rule.Analyze(root, relativePath));
                }

                if (check005)
                {
                    findings.AddRange(_sql005Rule.Analyze(root, relativePath, syncDbMethodNames));
                }

                if (check006)
                {
                    findings.AddRange(_sql006Rule.Analyze(root, relativePath));
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                // Не останавливаем анализ всего репозитория из-за сбоя разбора отдельного файла
            }
        }

        return findings;
    }

    private static IEnumerable<string> EnumerateSourceFiles(string directory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return file;
        }

        foreach (var subdirectory in Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var directoryName = Path.GetFileName(subdirectory);

            if (IgnoredDirectoryNames.Contains(directoryName))
            {
                continue;
            }

            var attributes = File.GetAttributes(subdirectory);

            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                continue;
            }

            foreach (var file in EnumerateSourceFiles(subdirectory, cancellationToken))
            {
                yield return file;
            }
        }
    }
}
