using Application.Analyzers;
using CSharpAnalyzer.Rules;
using Domain.Enums;
using Microsoft.CodeAnalysis.CSharp;

namespace CSharpAnalyzer;

public sealed class CSharpAnalyzer : IAnalyzer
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

    private readonly LargeClassRule _largeClassRule = new();
    private readonly LongMethodRule _longMethodRule = new();

    public AnalyzerType Type => AnalyzerType.CSharp;

    public async Task<IReadOnlyList<AnalyzerFinding>> AnalyzeAsync(AnalyzerContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(context.RepositoryPath))
            throw new ArgumentException("Repository path must not be empty.", nameof(context));

        var repositoryPath = Path.GetFullPath(context.RepositoryPath);

        if (!Directory.Exists(repositoryPath))
        {
            throw new DirectoryNotFoundException($"Repository path not found: {repositoryPath}");
        }

        var checkLargeClass = !context.IsRuleDisabled("CSHARP001");
        var checkLongMethod = !context.IsRuleDisabled("CSHARP002");

        if (!checkLargeClass && !checkLongMethod)
        {
            return [];
        }

        var classMaxLines = context.GetIntSetting("CSHARP001", "maxLines", LargeClassRule.DefaultMaxLines);
        var classIgnoreBlankAndComments = context.GetBoolSetting("CSHARP001", "ignoreBlankAndComments", LargeClassRule.DefaultIgnoreBlankAndComments);
        var classIgnoreGeneratedFiles = context.GetBoolSetting("CSHARP001", "ignoreGeneratedFiles", LargeClassRule.DefaultIgnoreGeneratedFiles);

        var methodMaxLines = context.GetIntSetting("CSHARP002", "maxLines", LongMethodRule.DefaultMaxLines);
        var methodIgnoreBlankAndComments = context.GetBoolSetting("CSHARP002", "ignoreBlankAndComments", LongMethodRule.DefaultIgnoreBlankAndComments);

        var findings = new List<AnalyzerFinding>();

        foreach (var file in EnumerateSourceFiles(repositoryPath, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var sourceCode = await File.ReadAllTextAsync(file, cancellationToken);
            var tree = CSharpSyntaxTree.ParseText(sourceCode, cancellationToken: cancellationToken);
            var root = await tree.GetRootAsync(cancellationToken);
            var relativePath = Path.GetRelativePath(repositoryPath, file);

            if (checkLargeClass)
            {
                findings.AddRange(_largeClassRule.Analyze(
                    root,
                    relativePath,
                    classMaxLines,
                    classIgnoreBlankAndComments,
                    classIgnoreGeneratedFiles,
                    sourceCode));
            }

            if (checkLongMethod)
            {
                findings.AddRange(_longMethodRule.Analyze(
                    root,
                    relativePath,
                    methodMaxLines,
                    methodIgnoreBlankAndComments));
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
                continue;

            var attributes = File.GetAttributes(subdirectory);

            if ((attributes & FileAttributes.ReparsePoint) != 0)
                continue;

            foreach (var file in EnumerateSourceFiles(subdirectory, cancellationToken))
                yield return file;
        }
    }
}
