using System.Globalization;
using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace NetScope.Analyzers.CSharpAnalyzer.Rules;

/// <summary>
/// CSHARP010: Диагностики потока управления из легковесной in-memory CSharpCompilation
/// со строгим белым списком кодов (без dotnet build и без загрузки NuGet-пакетов).
/// </summary>
public sealed class CSharp010RoslynControlFlowRule
{
    public const string RuleCode = "CSHARP010";

    public static readonly IReadOnlyList<string> DefaultEnabledDiagnosticIds =
    [
        "CS0161",
        "CS0162",
        "CS0168",
        "CS0219",
        "CS1998"
    ];

    private static readonly Lazy<MetadataReference[]> BclReferences = new(LoadBclReferences);

    public IReadOnlyList<AnalyzerFinding> AnalyzeBatch(
        IReadOnlyList<(SyntaxTree Tree, string RelativePath)> syntaxTrees,
        IReadOnlyList<string>? enabledDiagnosticIds = null,
        CancellationToken cancellationToken = default)
    {
        if (syntaxTrees.Count == 0)
        {
            return [];
        }

        var idsSource = enabledDiagnosticIds is { Count: > 0 }
            ? enabledDiagnosticIds
            : DefaultEnabledDiagnosticIds;

        var allowedIds = new HashSet<string>(
            idsSource.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()),
            StringComparer.OrdinalIgnoreCase);

        if (allowedIds.Count == 0)
        {
            return [];
        }

        var pathByTree = new Dictionary<SyntaxTree, string>(syntaxTrees.Count);
        var trees = new List<SyntaxTree>(syntaxTrees.Count);

        foreach (var (tree, relativePath) in syntaxTrees)
        {
            if (pathByTree.TryAdd(tree, relativePath))
            {
                trees.Add(tree);
            }
        }

        try
        {
            var compilation = CSharpCompilation.Create(
                assemblyName: "NetScopeInMemoryAnalysis",
                syntaxTrees: trees,
                references: BclReferences.Value,
                options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            var findings = new List<AnalyzerFinding>();

            foreach (var diagnostic in compilation.GetDiagnostics(cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!allowedIds.Contains(diagnostic.Id))
                {
                    continue;
                }

                var sourceTree = diagnostic.Location.SourceTree;
                if (sourceTree is null || !pathByTree.TryGetValue(sourceTree, out var relativePath))
                {
                    continue;
                }

                var pos = diagnostic.Location.GetLineSpan().StartLinePosition;
                var message = diagnostic.GetMessage(CultureInfo.CurrentCulture);

                findings.Add(new AnalyzerFinding
                {
                    FilePath = relativePath,
                    LineNumber = pos.Line + 1,
                    ColumnNumber = pos.Character + 1,
                    DiagnosticCode = diagnostic.Id,
                    Rule = RuleCode,
                    Message = $"[{diagnostic.Id}] {message}",
                    Severity = string.Equals(diagnostic.Id, "CS0161", StringComparison.OrdinalIgnoreCase)
                        ? Severity.Error
                        : Severity.Warning,
                    Recommendation = "Устраните проблему потока управления или неиспользуемую переменную, выявленную компилятором Roslyn."
                });
            }

            return findings;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            // Сбой построения in-memory компиляции не должен прерывать работу всего анализатора.
            return [];
        }
    }

    private static MetadataReference[] LoadBclReferences()
    {
        var desiredAssemblies = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "System.Private.CoreLib.dll",
            "System.Runtime.dll",
            "System.Collections.dll",
            "System.Linq.dll",
            "System.Console.dll",
            "System.Threading.Tasks.dll",
            "System.Threading.dll",
            "netstandard.dll"
        };

        var references = new List<MetadataReference>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string tpa)
        {
            foreach (var assemblyPath in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var fileName = Path.GetFileName(assemblyPath);
                if (desiredAssemblies.Contains(fileName) &&
                    File.Exists(assemblyPath) &&
                    seenPaths.Add(assemblyPath))
                {
                    references.Add(MetadataReference.CreateFromFile(assemblyPath));
                }
            }
        }

        if (references.Count == 0)
        {
            var fallbackTypes = new[]
            {
                typeof(object),
                typeof(Console),
                typeof(Enumerable),
                typeof(List<>),
                typeof(Task)
            };

            foreach (var type in fallbackTypes)
            {
                var location = type.Assembly.Location;
                if (!string.IsNullOrEmpty(location) && File.Exists(location) && seenPaths.Add(location))
                {
                    references.Add(MetadataReference.CreateFromFile(location));
                }
            }
        }

        return [.. references];
    }
}
