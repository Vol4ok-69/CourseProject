using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis.CSharp;
using NetScope.Analyzers.SecurityAnalyzer.Rules;

namespace NetScope.Analyzers.SecurityAnalyzer;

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
    private readonly Sec006UnsafeDeserializationRule _sec006Rule = new();
    private readonly Sec007ProcessCommandInjectionRule _sec007Rule = new();
    private readonly Sec008WeakRandomRule _sec008Rule = new();
    private readonly Sec009InsecureHttpUrlRule _sec009Rule = new();
    private readonly (string Code, ISecurityRule Rule)[] _otherCsharpRules =
    [
        (Sec003InsecureCorsRule.RuleCode, new Sec003InsecureCorsRule()),
        (Sec004WeakCryptoRule.RuleCode, new Sec004WeakCryptoRule()),
        (Sec005DisabledCertificateValidationRule.RuleCode, new Sec005DisabledCertificateValidationRule())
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

        var checkSec001 = !context.IsRuleDisabled(Sec001HardcodedSecretsRule.RuleCode);
        var checkSec002 = !context.IsRuleDisabled(Sec002PlaintextConfigSecretsRule.RuleCode);
        var checkSec006 = !context.IsRuleDisabled(Sec006UnsafeDeserializationRule.RuleCode);
        var checkSec007 = !context.IsRuleDisabled(Sec007ProcessCommandInjectionRule.RuleCode);
        var checkSec008 = !context.IsRuleDisabled(Sec008WeakRandomRule.RuleCode);
        var checkSec009 = !context.IsRuleDisabled(Sec009InsecureHttpUrlRule.RuleCode);
        var activeOtherRules = _otherCsharpRules.Where(r => !context.IsRuleDisabled(r.Code)).ToArray();

        if (!checkSec001 && !checkSec002 && !checkSec006 && !checkSec007 && !checkSec008 && !checkSec009 && activeOtherRules.Length == 0)
        {
            return findings;
        }

        var sec001Placeholders = context.GetStringArraySetting(Sec001HardcodedSecretsRule.RuleCode, "additionalPlaceholders");
        var sec001ExcludedPaths = context.GetStringArraySetting(Sec001HardcodedSecretsRule.RuleCode, "excludedPaths");
        var sec002Placeholders = context.GetStringArraySetting(Sec002PlaintextConfigSecretsRule.RuleCode, "additionalPlaceholders");
        var sec002ExcludedPaths = context.GetStringArraySetting(Sec002PlaintextConfigSecretsRule.RuleCode, "excludedPaths");
        var sec007IgnoreConstantFileName = context.GetBoolSetting(
            Sec007ProcessCommandInjectionRule.RuleCode,
            "ignoreConstantFileName",
            Sec007ProcessCommandInjectionRule.DefaultIgnoreConstantFileName);
        var sec008Keywords = context.GetStringArraySetting(Sec008WeakRandomRule.RuleCode, "sensitiveKeywords");
        var sec009AllowedHosts = context.GetStringArraySetting(Sec009InsecureHttpUrlRule.RuleCode, "allowedHosts");

        // 1. Анализ C#-файлов
        if (checkSec001 || checkSec006 || checkSec007 || checkSec008 || checkSec009 || activeOtherRules.Length > 0)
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

                    if (checkSec006)
                    {
                        findings.AddRange(_sec006Rule.Analyze(root, relativePath));
                    }

                    if (checkSec007)
                    {
                        findings.AddRange(_sec007Rule.Analyze(root, relativePath, sec007IgnoreConstantFileName));
                    }

                    if (checkSec008)
                    {
                        findings.AddRange(_sec008Rule.Analyze(root, relativePath, sec008Keywords));
                    }

                    if (checkSec009)
                    {
                        findings.AddRange(_sec009Rule.Analyze(root, relativePath, sec009AllowedHosts));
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
