using Application.Analyzers;
using Domain.Enums;
using Microsoft.CodeAnalysis.CSharp;
using SecurityAnalyzer.Rules;

namespace SecurityAnalyzer;

public sealed class SecurityAnalyzer : IAnalyzer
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

    private readonly Sec001HardcodedSecretsRule _sec001Rule = new();
    private readonly (string Code, ISecurityRule Rule)[] _otherCsharpRules =
    [
        ("SEC003", new Sec003InsecureCorsRule()),
        ("SEC004", new Sec004WeakCryptoRule()),
        ("SEC005", new Sec005DisabledCertificateValidationRule())
    ];

    private readonly Sec002PlaintextConfigSecretsRule _configRule = new();

    public AnalyzerType Type => AnalyzerType.Security;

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

        var findings = new List<AnalyzerFinding>();

        var checkSec001 = !context.IsRuleDisabled("SEC001");
        var checkSec002 = !context.IsRuleDisabled("SEC002");
        var activeOtherRules = _otherCsharpRules.Where(r => !context.IsRuleDisabled(r.Code)).ToArray();

        if (!checkSec001 && !checkSec002 && activeOtherRules.Length == 0)
        {
            return findings;
        }

        var sec001Placeholders = context.GetStringArraySetting("SEC001", "additionalPlaceholders");
        var sec001ExcludedPaths = context.GetStringArraySetting("SEC001", "excludedPaths");
        var sec002Placeholders = context.GetStringArraySetting("SEC002", "additionalPlaceholders");
        var sec002ExcludedPaths = context.GetStringArraySetting("SEC002", "excludedPaths");

        // 1. Анализ C#-файлов
        if (checkSec001 || activeOtherRules.Length > 0)
        {
            foreach (var file in EnumerateFiles(repositoryPath, "*.cs", cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var sourceCode = await File.ReadAllTextAsync(file, cancellationToken);
                    var relativePath = Path.GetRelativePath(repositoryPath, file);

                    var tree = CSharpSyntaxTree.ParseText(sourceCode, cancellationToken: cancellationToken);
                    var root = await tree.GetRootAsync(cancellationToken);

                    if (checkSec001)
                    {
                        findings.AddRange(_sec001Rule.Analyze(root, relativePath, sec001Placeholders, sec001ExcludedPaths));
                    }

                    foreach (var (_, rule) in activeOtherRules)
                    {
                        findings.AddRange(rule.Analyze(root, relativePath));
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
        }

        // 2. Анализ конфигурационных файлов appsettings*.json
        if (checkSec002)
        {
            foreach (var file in EnumerateFiles(repositoryPath, "appsettings*.json", cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var jsonContent = await File.ReadAllTextAsync(file, cancellationToken);
                    var relativePath = Path.GetRelativePath(repositoryPath, file);

                    findings.AddRange(_configRule.Analyze(jsonContent, relativePath, sec002Placeholders, sec002ExcludedPaths));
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
        }

        return findings;
    }

    private static IEnumerable<string> EnumerateFiles(string directory, string searchPattern, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string[] files;
        try
        {
            files = Directory.GetFiles(directory, searchPattern, SearchOption.TopDirectoryOnly);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            yield break;
        }

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return file;
        }

        string[] subdirectories;
        try
        {
            subdirectories = Directory.GetDirectories(directory, "*", SearchOption.TopDirectoryOnly);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            yield break;
        }

        foreach (var subdirectory in subdirectories)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var directoryName = Path.GetFileName(subdirectory);
            if (IgnoredDirectoryNames.Contains(directoryName))
            {
                continue;
            }

            try
            {
                var attributes = File.GetAttributes(subdirectory);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                continue;
            }

            foreach (var file in EnumerateFiles(subdirectory, searchPattern, cancellationToken))
            {
                yield return file;
            }
        }
    }
}
