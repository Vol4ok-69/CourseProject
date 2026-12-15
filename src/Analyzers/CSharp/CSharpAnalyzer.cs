using NetScope.Backend.Application.Analyzers;
using NetScope.Analyzers.CSharpAnalyzer.Rules;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace NetScope.Analyzers.CSharpAnalyzer;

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

    private readonly CSharp001LargeClassRule _largeClassRule = new();
    private readonly CSharp002LongMethodRule _longMethodRule = new();
    private readonly CSharp003AsyncVoidRule _asyncVoidRule = new();
    private readonly CSharp004SyncOverAsyncRule _syncOverAsyncRule = new();
    private readonly CSharp005EmptyCatchBlockRule _emptyCatchRule = new();
    private readonly CSharp006DeepNestingRule _deepNestingRule = new();
    private readonly CSharp007CyclomaticComplexityRule _complexityRule = new();
    private readonly CSharp008TooManyParametersRule _tooManyParametersRule = new();
    private readonly CSharp009RoslynSyntaxErrorsRule _syntaxErrorsRule = new();
    private readonly CSharp010RoslynControlFlowRule _controlFlowRule = new();
    private readonly CSharp011CollectionInitializationRule _collectionInitRule = new();
    private readonly CSharp012TooManyConstructorDependenciesRule _ctorDependenciesRule = new();
    private readonly CSharp013MissingCancellationTokenRule _missingCancellationTokenRule = new();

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

        var check001 = !context.IsRuleDisabled(CSharp001LargeClassRule.RuleCode);
        var check002 = !context.IsRuleDisabled(CSharp002LongMethodRule.RuleCode);
        var check003 = !context.IsRuleDisabled(CSharp003AsyncVoidRule.RuleCode);
        var check004 = !context.IsRuleDisabled(CSharp004SyncOverAsyncRule.RuleCode);
        var check005 = !context.IsRuleDisabled(CSharp005EmptyCatchBlockRule.RuleCode);
        var check006 = !context.IsRuleDisabled(CSharp006DeepNestingRule.RuleCode);
        var check007 = !context.IsRuleDisabled(CSharp007CyclomaticComplexityRule.RuleCode);
        var check008 = !context.IsRuleDisabled(CSharp008TooManyParametersRule.RuleCode);
        var check009 = !context.IsRuleDisabled(CSharp009RoslynSyntaxErrorsRule.RuleCode);
        var check010 = !context.IsRuleDisabled(CSharp010RoslynControlFlowRule.RuleCode);
        var check011 = !context.IsRuleDisabled(CSharp011CollectionInitializationRule.RuleCode);
        var check012 = !context.IsRuleDisabled(CSharp012TooManyConstructorDependenciesRule.RuleCode);
        var check013 = !context.IsRuleDisabled(CSharp013MissingCancellationTokenRule.RuleCode);

        if (!check001 && !check002 && !check003 && !check004 && !check005 && !check006 &&
            !check007 && !check008 && !check009 && !check010 && !check011 && !check012 && !check013)
        {
            return [];
        }

        var classMaxLines = context.GetIntSetting(CSharp001LargeClassRule.RuleCode, "maxLines", CSharp001LargeClassRule.DefaultMaxLines);
        var classIgnoreBlankAndComments = context.GetBoolSetting(CSharp001LargeClassRule.RuleCode, "ignoreBlankAndComments", CSharp001LargeClassRule.DefaultIgnoreBlankAndComments);
        var classIgnoreGeneratedFiles = context.GetBoolSetting(CSharp001LargeClassRule.RuleCode, "ignoreGeneratedFiles", CSharp001LargeClassRule.DefaultIgnoreGeneratedFiles);

        var methodMaxLines = context.GetIntSetting(CSharp002LongMethodRule.RuleCode, "maxLines", CSharp002LongMethodRule.DefaultMaxLines);
        var methodIgnoreBlankAndComments = context.GetBoolSetting(CSharp002LongMethodRule.RuleCode, "ignoreBlankAndComments", CSharp002LongMethodRule.DefaultIgnoreBlankAndComments);

        var ignoreEventHandlers = context.GetBoolSetting(CSharp003AsyncVoidRule.RuleCode, "ignoreEventHandlers", CSharp003AsyncVoidRule.DefaultIgnoreEventHandlers);

        var onlyInsideAsyncMethods = context.GetBoolSetting(CSharp004SyncOverAsyncRule.RuleCode, "onlyInsideAsyncMethods", CSharp004SyncOverAsyncRule.DefaultOnlyInsideAsyncMethods);
        var allowInMain = context.GetBoolSetting(CSharp004SyncOverAsyncRule.RuleCode, "allowInMain", CSharp004SyncOverAsyncRule.DefaultAllowInMain);

        var allowCommentOnly = context.GetBoolSetting(CSharp005EmptyCatchBlockRule.RuleCode, "allowCommentOnly", CSharp005EmptyCatchBlockRule.DefaultAllowCommentOnly);
        var ignoredExceptions = context.GetStringArraySetting(CSharp005EmptyCatchBlockRule.RuleCode, "ignoredExceptions");

        var maxDepth = context.GetIntSetting(CSharp006DeepNestingRule.RuleCode, "maxDepth", CSharp006DeepNestingRule.DefaultMaxDepth);
        var maxComplexity = context.GetIntSetting(CSharp007CyclomaticComplexityRule.RuleCode, "maxComplexity", CSharp007CyclomaticComplexityRule.DefaultMaxComplexity);

        var maxParameters = context.GetIntSetting(CSharp008TooManyParametersRule.RuleCode, "maxParameters", CSharp008TooManyParametersRule.DefaultMaxParameters);
        var ignoreConstructors = context.GetBoolSetting(CSharp008TooManyParametersRule.RuleCode, "ignoreConstructors", CSharp008TooManyParametersRule.DefaultIgnoreConstructors);

        var includeSyntaxWarnings = context.GetBoolSetting(CSharp009RoslynSyntaxErrorsRule.RuleCode, "includeWarnings", CSharp009RoslynSyntaxErrorsRule.DefaultIncludeWarnings);
        var enabledDiagnosticIds = context.GetStringArraySetting(CSharp010RoslynControlFlowRule.RuleCode, "enabledDiagnosticIds");
        var targetCSharpVersion = context.GetIntSetting(CSharp011CollectionInitializationRule.RuleCode, "targetCSharpVersion", CSharp011CollectionInitializationRule.DefaultTargetCSharpVersion);
        var maxDependencies = context.GetIntSetting(CSharp012TooManyConstructorDependenciesRule.RuleCode, "maxDependencies", CSharp012TooManyConstructorDependenciesRule.DefaultMaxDependencies);

        var ignorePrivateMethods = context.GetBoolSetting(CSharp013MissingCancellationTokenRule.RuleCode, "ignorePrivateMethods", CSharp013MissingCancellationTokenRule.DefaultIgnorePrivateMethods);
        var ignoreInterfaces = context.GetBoolSetting(CSharp013MissingCancellationTokenRule.RuleCode, "ignoreInterfaces", CSharp013MissingCancellationTokenRule.DefaultIgnoreInterfaces);

        var findings = new List<AnalyzerFinding>();
        var treesForControlFlow = check010 ? new List<(SyntaxTree Tree, string RelativePath)>() : null;

        foreach (var file in EnumerateSourceFiles(repositoryPath, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var sourceCode = await File.ReadAllTextAsync(file, cancellationToken);
                var relativePath = Path.GetRelativePath(repositoryPath, file);
                var tree = CSharpSyntaxTree.ParseText(sourceCode, path: relativePath, cancellationToken: cancellationToken);
                var root = await tree.GetRootAsync(cancellationToken);

                if (check001)
                {
                    findings.AddRange(_largeClassRule.Analyze(
                        root,
                        relativePath,
                        classMaxLines,
                        classIgnoreBlankAndComments,
                        classIgnoreGeneratedFiles,
                        sourceCode));
                }

                if (check002)
                {
                    findings.AddRange(_longMethodRule.Analyze(
                        root,
                        relativePath,
                        methodMaxLines,
                        methodIgnoreBlankAndComments));
                }

                if (check003)
                {
                    findings.AddRange(_asyncVoidRule.Analyze(root, relativePath, ignoreEventHandlers, sourceCode));
                }

                if (check004)
                {
                    findings.AddRange(_syncOverAsyncRule.Analyze(root, relativePath, onlyInsideAsyncMethods, allowInMain, sourceCode));
                }

                if (check005)
                {
                    findings.AddRange(_emptyCatchRule.Analyze(root, relativePath, allowCommentOnly, ignoredExceptions, sourceCode));
                }

                if (check006)
                {
                    findings.AddRange(_deepNestingRule.Analyze(root, relativePath, maxDepth, sourceCode));
                }

                if (check007)
                {
                    findings.AddRange(_complexityRule.Analyze(root, relativePath, maxComplexity, sourceCode));
                }

                if (check008)
                {
                    findings.AddRange(_tooManyParametersRule.Analyze(root, relativePath, maxParameters, ignoreConstructors, sourceCode));
                }

                if (check009)
                {
                    findings.AddRange(_syntaxErrorsRule.Analyze(tree, relativePath, includeSyntaxWarnings, sourceCode, cancellationToken));
                }

                if (check010 && !LineCounter.IsGeneratedFile(relativePath, sourceCode))
                {
                    treesForControlFlow!.Add((tree, relativePath));
                }

                if (check011)
                {
                    findings.AddRange(_collectionInitRule.Analyze(root, relativePath, targetCSharpVersion, sourceCode));
                }

                if (check012)
                {
                    findings.AddRange(_ctorDependenciesRule.Analyze(root, relativePath, maxDependencies, sourceCode));
                }

                if (check013)
                {
                    findings.AddRange(_missingCancellationTokenRule.Analyze(root, relativePath, ignorePrivateMethods, ignoreInterfaces, sourceCode));
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                // Не останавливаем анализ всего репозитория из-за сбоя чтения/разбора отдельного файла.
            }
        }

        if (check010 && treesForControlFlow is { Count: > 0 })
        {
            findings.AddRange(_controlFlowRule.AnalyzeBatch(treesForControlFlow, enabledDiagnosticIds, cancellationToken));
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
