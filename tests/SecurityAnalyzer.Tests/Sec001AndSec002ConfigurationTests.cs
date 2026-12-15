using NetScope.Backend.Application.Analyzers;
using Microsoft.CodeAnalysis.CSharp;
using NetScope.Analyzers.SecurityAnalyzer.Rules;
using System.Text.Json;
using Xunit;

namespace NetScope.Analyzers.SecurityAnalyzer.Tests;

public class Sec001AndSec002ConfigurationTests
{
    [Fact]
    public void Sec001_ShouldRespectAdditionalPlaceholdersAndExcludedPaths()
    {
        const string source = """
        public class Sample
        {
            private const string ApiKey = "DEMO_NOT_A_SECRET";
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new Sec001HardcodedSecretsRule();

        // Без доп. настроек — срабатывает
        Assert.Single(rule.Analyze(root, "src/App/Sample.cs"));

        // С additionalPlaceholders — пропускает
        Assert.Empty(rule.Analyze(root, "src/App/Sample.cs", ["DEMO_NOT_A_SECRET"], null));

        // С excludedPaths (glob) — пропускает
        Assert.Empty(rule.Analyze(root, "tests/Fixtures/Sample.cs", null, ["tests/**/*.cs"]));
        Assert.Single(rule.Analyze(root, "src/App/Sample.cs", null, ["tests/**/*.cs"]));
    }

    [Fact]
    public void Sec002_ShouldRespectAdditionalPlaceholdersAndExcludedPaths()
    {
        const string json = """
        {
          "Jwt": {
            "Secret": "LOCAL_DEV_DUMMY"
          }
        }
        """;

        var rule = new Sec002PlaintextConfigSecretsRule();

        Assert.Single(rule.Analyze(json, "src/Api/appsettings.json"));
        Assert.Empty(rule.Analyze(json, "src/Api/appsettings.json", ["LOCAL_DEV_DUMMY"], null));
        Assert.Empty(rule.Analyze(json, "tests/Fixtures/appsettings.test.json", null, ["**/appsettings.test.json"]));
        Assert.Single(rule.Analyze(json, "src/Api/appsettings.json", null, ["**/appsettings.test.json"]));
    }

    [Fact]
    public async Task SecurityAnalyzer_ShouldSkipDisabledRulesAndApplyContextConfiguration()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "netscope-sec-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(tempDir, "Sample.cs"),
                """
                public class Sample
                {
                    private const string ApiKey = "CUSTOM_PLACEHOLDER";
                }
                """);

            await File.WriteAllTextAsync(
                Path.Combine(tempDir, "appsettings.json"),
                """
                {
                  "Jwt": {
                    "Secret": "real-secret-value-123"
                  }
                }
                """);

            var analyzer = new SecurityAnalyzer();

            // Отключаем SEC002 и добавляем CUSTOM_PLACEHOLDER в SEC001
            var context = new AnalyzerContext
            {
                RepositoryPath = tempDir,
                CommitHash = "abcdef1",
                DisabledRuleCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SEC002" },
                RuleConfigurations = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
                {
                    ["SEC001"] = JsonSerializer.SerializeToElement(new
                    {
                        additionalPlaceholders = new[] { "CUSTOM_PLACEHOLDER" },
                        excludedPaths = Array.Empty<string>()
                    })
                }
            };

            var findings = await analyzer.AnalyzeAsync(context);
            Assert.Empty(findings);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }
}
