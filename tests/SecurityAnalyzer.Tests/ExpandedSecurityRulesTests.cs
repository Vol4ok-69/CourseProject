using System.Text.Json;
using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis.CSharp;
using NetScope.Analyzers.SecurityAnalyzer.Rules;
using Xunit;

namespace NetScope.Analyzers.SecurityAnalyzer.Tests;

public class ExpandedSecurityRulesTests
{
    [Fact]
    public void Sec006_FlagsUnsafeFormattersAndTypeNameHandling_AndAllowsTypeNameHandlingNone()
    {
        const string source = """
        public class Sample
        {
            public void Test()
            {
                var bf = new BinaryFormatter();
                var settings1 = new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.All };
                var settings2 = new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.None };
            }
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new Sec006UnsafeDeserializationRule();

        var findings = rule.Analyze(root, "Sample.cs");
        Assert.Equal(2, findings.Count);
        Assert.All(findings, f =>
        {
            Assert.Equal("SEC006", f.Rule);
            Assert.Equal(Severity.Critical, f.Severity);
            Assert.True(f.LineNumber > 0);
            Assert.True(f.ColumnNumber > 0);
        });
    }

    [Fact]
    public void Sec007_FlagsDynamicProcessStart_AndRespectsIgnoreConstantFileName()
    {
        const string source = """
        using System.Diagnostics;
        public class Sample
        {
            public void Run(string userArg)
            {
                Process.Start("git", $"status {userArg}");
                Process.Start("cmd.exe", $"/c {userArg}");
                Process.Start("git", "status");
                var psi = new ProcessStartInfo { FileName = userArg, Arguments = "--version" };
            }
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new Sec007ProcessCommandInjectionRule();

        // По умолчанию: динамические аргументы у git, динамические у cmd.exe, динамический FileName в psi = 3
        var defaultFindings = rule.Analyze(root, "Sample.cs");
        Assert.Equal(3, defaultFindings.Count);
        Assert.All(defaultFindings, f => Assert.Equal("SEC007", f.Rule));

        // С ignoreConstantFileName = true: git с константным FileName пропускается, cmd.exe и динамический psi остаются = 2
        var relaxedFindings = rule.Analyze(root, "Sample.cs", ignoreConstantFileName: true);
        Assert.Equal(2, relaxedFindings.Count);
    }

    [Fact]
    public void Sec007_DoesNotFlagSafeProcessStartInfoVariableOrCreation()
    {
        const string source = """
        using System.Diagnostics;
        public class Sample
        {
            public void Run(string userArg)
            {
                var startInfo = new ProcessStartInfo("git");
                startInfo.ArgumentList.Add(userArg);
                Process.Start(startInfo);

                Process.Start(new ProcessStartInfo("git", "status"));
            }
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new Sec007ProcessCommandInjectionRule();

        var findings = rule.Analyze(root, "Sample.cs");
        Assert.Empty(findings);
    }

    [Fact]
    public void Sec008_FlagsRandomInSensitiveContext_AndIgnoresNonSecurityRandom()
    {
        const string source = """
        using System;
        public class Sample
        {
            public string GenerateResetToken()
            {
                var rnd = new Random();
                return rnd.Next().ToString();
            }

            public int RollDice()
            {
                return Random.Shared.Next(1, 7);
            }

            public string CreateCustomNonce()
            {
                return Random.Shared.Next().ToString();
            }
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new Sec008WeakRandomRule();

        var findings = rule.Analyze(root, "Sample.cs");
        Assert.Equal(2, findings.Count);
        Assert.All(findings, f => Assert.Equal("SEC008", f.Rule));

        var customFindings = rule.Analyze(root, "Sample.cs", ["dice"]);
        var single = Assert.Single(customFindings);
        Assert.Equal(12, single.LineNumber);
    }

    [Fact]
    public void Sec009_FlagsInsecureHttpUrls_AndRespectsAllowedHosts()
    {
        const string source = """
        public class Sample
        {
            private const string Local = "http://localhost:5000/api";
            private const string Schema = "http://schemas.microsoft.com/2003/10/Serialization/";
            private const string External = "http://api.example.com/v1/users";
            private const string Secure = "https://api.example.com/v1/users";
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new Sec009InsecureHttpUrlRule();

        var findings = rule.Analyze(root, "Sample.cs");
        var finding = Assert.Single(findings);
        Assert.Equal("SEC009", finding.Rule);
        Assert.Contains("api.example.com", finding.Message);

        Assert.Empty(rule.Analyze(root, "Sample.cs", ["localhost", "schemas.microsoft.com", "api.example.com"]));
    }

    [Fact]
    public async Task SecurityAnalyzer_RespectsDisabledRuleCodesAndNewConfigurations()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "netscope-sec-b2-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(tempDir, "Sample.cs"),
                """
                using System.Diagnostics;
                public class Sample
                {
                    public void Run(string arg)
                    {
                        Process.Start("git", arg);
                        var url = "http://custom.internal/endpoint";
                        var bf = new BinaryFormatter();
                    }
                }
                """);

            var analyzer = new SecurityAnalyzer();
            var context = new AnalyzerContext
            {
                RepositoryPath = tempDir,
                CommitHash = "abcdef1",
                DisabledRuleCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SEC006" },
                RuleConfigurations = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
                {
                    ["SEC007"] = JsonSerializer.SerializeToElement(new { ignoreConstantFileName = true }),
                    ["SEC009"] = JsonSerializer.SerializeToElement(new { allowedHosts = new[] { "custom.internal" } })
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
