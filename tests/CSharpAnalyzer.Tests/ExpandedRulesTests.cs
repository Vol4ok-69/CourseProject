using System.Text.Json;
using NetScope.Backend.Application.Analyzers;
using NetScope.Analyzers.CSharpAnalyzer.Rules;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace NetScope.Analyzers.CSharpAnalyzer.Tests;

public class ExpandedRulesTests
{
    [Fact]
    public void CSharp003_FlagsAsyncVoid_AndSkipsEventHandlersByDefault()
    {
        const string source = """
        using System;
        public class Sample
        {
            public async void DoWork() { await System.Threading.Tasks.Task.CompletedTask; }
            private async void OnClick(object? sender, EventArgs e) { await System.Threading.Tasks.Task.CompletedTask; }
            public async System.Threading.Tasks.Task OkAsync() { await System.Threading.Tasks.Task.CompletedTask; }
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new CSharp003AsyncVoidRule();

        var defaultFindings = rule.Analyze(root, "Sample.cs");
        var finding = Assert.Single(defaultFindings);
        Assert.Equal("CSHARP003", finding.Rule);
        Assert.Equal(4, finding.LineNumber);
        Assert.True(finding.ColumnNumber > 0);

        var strictFindings = rule.Analyze(root, "Sample.cs", ignoreEventHandlers: false);
        Assert.Equal(2, strictFindings.Count);
    }

    [Fact]
    public void CSharp004_FlagsSyncOverAsyncInAsyncMethods_AndAllowsMainAndSyncByDefault()
    {
        const string source = """
        using System.Threading.Tasks;
        public class Sample
        {
            public async Task BadAsync(Task<int> t)
            {
                var a = t.Result;
                t.Wait();
                var b = t.GetAwaiter().GetResult();
            }

            public int SyncMethod(Task<int> t) => t.Result;

            public static void Main()
            {
                Task.CompletedTask.Wait();
            }
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new CSharp004SyncOverAsyncRule();

        var defaultFindings = rule.Analyze(root, "Sample.cs");
        Assert.Equal(3, defaultFindings.Count);
        Assert.All(defaultFindings, f => Assert.Equal("CSHARP004", f.Rule));

        var allMethods = rule.Analyze(root, "Sample.cs", onlyInsideAsyncMethods: false, allowInMain: true);
        Assert.Equal(4, allMethods.Count);

        var includeMain = rule.Analyze(root, "Sample.cs", onlyInsideAsyncMethods: false, allowInMain: false);
        Assert.Equal(5, includeMain.Count);
    }

    [Fact]
    public void CSharp005_FlagsEmptyCatch_AndRespectsCommentOnlyAndIgnoredExceptions()
    {
        const string source = """
        using System;
        public class Sample
        {
            public void Test()
            {
                try { } catch (Exception) { }
                try { } catch (InvalidOperationException) { /* ignored */ }
                try { } catch (ArgumentException ex) { Console.WriteLine(ex); }
            }
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new CSharp005EmptyCatchBlockRule();

        Assert.Equal(2, rule.Analyze(root, "Sample.cs").Count);
        Assert.Single(rule.Analyze(root, "Sample.cs", allowCommentOnly: true));
        Assert.Empty(rule.Analyze(root, "Sample.cs", allowCommentOnly: true, ignoredExceptions: ["Exception"]));
    }

    [Fact]
    public void CSharp006_FlagsDeepNesting_AndDoesNotCountElseIfChainAsExtraDepth()
    {
        const string elseIfSource = """
        public class Sample
        {
            public int Chain(int x)
            {
                if (x == 1) return 1;
                else if (x == 2) return 2;
                else if (x == 3) return 3;
                else if (x == 4) return 4;
                else if (x == 5) return 5;
                else if (x == 6) return 6;
                return 0;
            }
        }
        """;

        const string deepSource = """
        public class Sample
        {
            public void Deep(bool a, bool b, bool c, bool d, bool e)
            {
                if (a)
                {
                    if (b)
                    {
                        if (c)
                        {
                            if (d)
                            {
                                if (e) { }
                            }
                        }
                    }
                }
            }
        }
        """;

        var rule = new CSharp006DeepNestingRule();
        Assert.Empty(rule.Analyze(CSharpSyntaxTree.ParseText(elseIfSource).GetRoot(), "Chain.cs"));

        var findings = rule.Analyze(CSharpSyntaxTree.ParseText(deepSource).GetRoot(), "Deep.cs");
        var finding = Assert.Single(findings);
        Assert.Equal("CSHARP006", finding.Rule);
        Assert.True(finding.LineNumber > 0);
        Assert.True(finding.ColumnNumber > 0);
    }

    [Fact]
    public void CSharp007_FlagsHighCyclomaticComplexity_AndIgnoresSimpleMethods()
    {
        const string complexSource = """
        public class Sample
        {
            public int Evaluate(int x, bool a, bool b)
            {
                if (x > 0 && a || b) return 1;
                if (x > 1) return 2;
                if (x > 2) return 3;
                if (x > 3) return 4;
                if (x > 4) return 5;
                if (x > 5) return 6;
                if (x > 6) return 7;
                if (x > 7) return 8;
                if (x > 8) return 9;
                if (x > 9) return 10;
                if (x > 10) return 11;
                if (x > 11) return 12;
                if (x > 12) return 13;
                return x > 13 ? 14 : 0;
            }

            public int Simple(int x) => x + 1;
        }
        """;

        var rule = new CSharp007CyclomaticComplexityRule();
        var findings = rule.Analyze(CSharpSyntaxTree.ParseText(complexSource).GetRoot(), "Sample.cs");
        var finding = Assert.Single(findings);
        Assert.Equal("CSHARP007", finding.Rule);
        Assert.Contains("Evaluate", finding.Message);
    }

    [Fact]
    public void CSharp008_FlagsTooManyParameters_AndRespectsIgnoreConstructors()
    {
        const string source = """
        public class Sample
        {
            public Sample(int a, int b, int c, int d, int e, int f, int g) { }
            public void Run(int a, int b, int c, int d, int e, int f, int g) { }
            public void Ok(int a, int b) { }
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new CSharp008TooManyParametersRule();

        Assert.Equal(2, rule.Analyze(root, "Sample.cs", maxParameters: 6, ignoreConstructors: false).Count);
        var methodOnly = rule.Analyze(root, "Sample.cs", maxParameters: 6, ignoreConstructors: true);
        var finding = Assert.Single(methodOnly);
        Assert.Equal("CSHARP008", finding.Rule);
        Assert.Contains("Run", finding.Message);
    }

    [Fact]
    public void CSharp009_ReportsRoslynSyntaxErrorsWithDiagnosticCode()
    {
        const string brokenSource = """
        public class Sample
        {
            public void Foo()
            {
                var x = 1
            }
        }
        """;

        const string validSource = "public class Ok { public void Foo() { var x = 1; } }";

        var rule = new CSharp009RoslynSyntaxErrorsRule();

        var findings = rule.Analyze(CSharpSyntaxTree.ParseText(brokenSource), "Broken.cs");
        Assert.NotEmpty(findings);
        Assert.Contains(findings, f => f.Rule == "CSHARP009" && f.DiagnosticCode == "CS1002" && f.Severity == Severity.Error);
        Assert.Empty(rule.Analyze(CSharpSyntaxTree.ParseText(validSource), "Ok.cs"));
    }

    [Fact]
    public void CSharp010_ReportsControlFlowDiagnostics_AndIgnoresMissingNuGetTypes()
    {
        const string source = """
        using NonExistent.NuGet.Package;
        using System.Threading.Tasks;

        public class Sample
        {
            public int MissingReturn(bool flag)
            {
                if (flag)
                {
                    return 1;
                }
            }

            public async Task NoAwait()
            {
                await Task.CompletedTask;
            }

            public void Unreachable()
            {
                return;
                var unused = 42;
            }

            public void UnknownTypeUsage(ExternalDto dto)
            {
                _ = dto;
            }
        }
        """;

        var tree = CSharpSyntaxTree.ParseText(source, path: "Sample.cs");
        var rule = new CSharp010RoslynControlFlowRule();

        var findings = rule.AnalyzeBatch([(tree, "Sample.cs")]);

        Assert.Contains(findings, f => f.Rule == "CSHARP010" && f.DiagnosticCode == "CS0161" && f.Severity == Severity.Error);
        Assert.Contains(findings, f => f.Rule == "CSHARP010" && f.DiagnosticCode == "CS0162");
        Assert.DoesNotContain(findings, f => f.DiagnosticCode is "CS0246" or "CS0103");
    }

    [Fact]
    public void CSharp011_SimplifiesExplicitCollections_AndSkipsVar()
    {
        const string source = """
        using System;
        using System.Collections.Generic;
        public class Sample
        {
            private List<int> _items = new List<int>();
            private int[] _arr = Array.Empty<int>();

            public void Test()
            {
                var inferred = new List<int>();
                List<string> explicitList = new List<string> { "a" };
            }
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new CSharp011CollectionInitializationRule();

        var findings = rule.Analyze(root, "Sample.cs", targetCSharpVersion: 12);
        Assert.Equal(3, findings.Count);
        Assert.Contains(findings, f => f.DiagnosticCode == "IDE0028");
        Assert.Contains(findings, f => f.DiagnosticCode == "IDE0300");
        Assert.DoesNotContain(findings, f => f.LineNumber == 10); // var inferred = new List<int>();
    }

    [Fact]
    public void CSharp012_FlagsTooManyConstructorAndPrimaryConstructorDependencies()
    {
        const string source = """
        public class Classic
        {
            public Classic(int a, int b, int c, int d, int e, int f, int g, int h) { }
        }

        public class Primary(int a, int b, int c, int d, int e, int f, int g, int h);

        public class Ok(int a, int b);
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new CSharp012TooManyConstructorDependenciesRule();

        var findings = rule.Analyze(root, "Sample.cs");
        Assert.Equal(2, findings.Count);
        Assert.All(findings, f => Assert.Equal("CSHARP012", f.Rule));
    }

    [Fact]
    public void CSharp013_FlagsMissingCancellationToken_AndSkipsPrivateOverrideAndTests()
    {
        const string source = """
        using System.Threading;
        using System.Threading.Tasks;

        public interface IService
        {
            Task FetchAsync();
            Task FetchWithTokenAsync(CancellationToken ct);
        }

        public class Sample
        {
            public async Task PublicWithoutTokenAsync() => await Task.CompletedTask;
            public async Task PublicWithTokenAsync(CancellationToken ct) => await Task.CompletedTask;
            private async Task PrivateWithoutTokenAsync() => await Task.CompletedTask;
            public override async Task OverriddenAsync() => await Task.CompletedTask;

            [Fact]
            public async Task TestMethodAsync() => await Task.CompletedTask;
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new CSharp013MissingCancellationTokenRule();

        var defaultFindings = rule.Analyze(root, "Sample.cs");
        Assert.Equal(2, defaultFindings.Count); // FetchAsync + PublicWithoutTokenAsync
        Assert.All(defaultFindings, f => Assert.Equal("CSHARP013", f.Rule));

        var includePrivate = rule.Analyze(root, "Sample.cs", ignorePrivateMethods: false, ignoreInterfaces: true);
        Assert.Equal(2, includePrivate.Count); // PublicWithoutTokenAsync + PrivateWithoutTokenAsync
    }

    [Fact]
    public async Task CSharpAnalyzer_RespectsDisabledRuleCodesAndRuleConfigurations()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "netscope-csharp-b1-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(tempDir, "Sample.cs"),
                """
                using System.Threading.Tasks;
                public class Sample
                {
                    public async void FireAndForget() => await Task.CompletedTask;
                    public void Many(int a, int b, int c, int d) { }
                }
                """);

            var analyzer = new CSharpAnalyzer();
            var context = new AnalyzerContext
            {
                RepositoryPath = tempDir,
                CommitHash = "abcdef1",
                DisabledRuleCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "CSHARP003",
                    "CSHARP013"
                },
                RuleConfigurations = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
                {
                    ["CSHARP008"] = JsonSerializer.SerializeToElement(new
                    {
                        maxParameters = 3,
                        ignoreConstructors = false
                    })
                }
            };

            var findings = await analyzer.AnalyzeAsync(context);
            Assert.DoesNotContain(findings, f => f.Rule == "CSHARP003");
            Assert.DoesNotContain(findings, f => f.Rule == "CSHARP013");
            Assert.Contains(findings, f => f.Rule == "CSHARP008");
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }
}
