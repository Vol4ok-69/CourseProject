using NetScope.Analyzers.CSharpAnalyzer.Rules;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace NetScope.Analyzers.CSharpAnalyzer.Tests;

public class CSharp002LongMethodRuleTests
{
    [Fact]
    public void Analyze_ShouldReportLongMethod()
    {
        var body = string.Join(Environment.NewLine, Enumerable.Repeat("        var value = 1;", 91));

        var source = $$"""
        public class TestClass
        {
            public void TestMethod()
            {
        {{body}}
            }
        }
        """;

        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();

        var rule = new CSharp002LongMethodRule();

        var findings = rule.Analyze(root, "TestClass.cs");

        Assert.Single(findings);
        Assert.Equal("CSHARP002", findings[0].Rule);
        Assert.Equal("TestClass.cs", findings[0].FilePath);
        Assert.Equal(5, findings[0].ColumnNumber);
    }

    [Fact]
    public void Analyze_ShouldNotReportMethodWithinDefaultThreshold()
    {
        var body = string.Join(Environment.NewLine, Enumerable.Repeat("        var value = 1;", 60));

        var source = $$"""
        public class TestClass
        {
            public void TestMethod()
            {
        {{body}}
            }
        }
        """;

        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();

        var rule = new CSharp002LongMethodRule();

        var findings = rule.Analyze(root, "TestClass.cs");

        Assert.Empty(findings);
    }

    [Fact]
    public void Analyze_ShouldIgnoreBlankLinesAndCommentsByDefault()
    {
        var lines = new List<string>();
        lines.AddRange(Enumerable.Repeat("        var value = 1;", 30));
        lines.AddRange(Enumerable.Repeat("", 40));
        lines.AddRange(Enumerable.Repeat("        // explanatory comment", 40));

        var source = $$"""
        public class TestClass
        {
            public void TestMethod()
            {
        {{string.Join(Environment.NewLine, lines)}}
            }
        }
        """;

        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();
        var rule = new CSharp002LongMethodRule();

        Assert.Empty(rule.Analyze(root, "TestClass.cs"));
        Assert.Single(rule.Analyze(root, "TestClass.cs", maxLines: 90, ignoreBlankAndComments: false));
    }

    [Fact]
    public void Analyze_ShouldRespectCustomMaxLines()
    {
        var body = string.Join(Environment.NewLine, Enumerable.Repeat("        var value = 1;", 20));

        var source = $$"""
        public class TestClass
        {
            public void TestMethod()
            {
        {{body}}
            }
        }
        """;

        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();
        var rule = new CSharp002LongMethodRule();

        Assert.Single(rule.Analyze(root, "TestClass.cs", maxLines: 15));
        Assert.Empty(rule.Analyze(root, "TestClass.cs", maxLines: 30));
    }

    [Fact]
    public void Analyze_ShouldNotReportShortMethod()
    {
        var source = """
        public class TestClass
        {
            public void TestMethod()
            {
                var value = 1;
            }
        }
        """;

        var tree = CSharpSyntaxTree.ParseText(source);
        var root = tree.GetRoot();

        var rule = new CSharp002LongMethodRule();

        var findings = rule.Analyze(root, "TestClass.cs");

        Assert.Empty(findings);
    }
}
