using System.Text.Json;
using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Domain.Enums;
using Microsoft.CodeAnalysis.CSharp;
using NetScope.Analyzers.SqlAnalyzer.Rules;
using Xunit;

namespace NetScope.Analyzers.SqlAnalyzer.Tests;

public class ExpandedSqlRulesTests
{
    [Fact]
    public void Sql003_FlagsDeleteUpdateWithoutWhereAndTruncate_AndAllowsWithWhere()
    {
        const string source = """
        public class Sample
        {
            public void Run(DbContext ctx)
            {
                ctx.Database.ExecuteSqlRaw("DELETE FROM Users");
                ctx.Database.ExecuteSqlRaw("UPDATE Users SET IsActive = 0");
                ctx.Database.ExecuteSqlRaw("TRUNCATE TABLE Logs");
                ctx.Database.ExecuteSqlRaw("DELETE FROM Users WHERE Id = 1");
                ctx.Database.ExecuteSqlRaw("UPDATE Users SET IsActive = 0 WHERE Id = 1");
            }
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new Sql003UnsafeDeleteUpdateRule();

        var defaultFindings = rule.Analyze(root, "Sample.cs", allowTruncate: false);
        Assert.Equal(3, defaultFindings.Count);
        Assert.All(defaultFindings, f =>
        {
            Assert.Equal("SQL003", f.Rule);
            Assert.Equal(Severity.Critical, f.Severity);
        });

        var allowTruncateFindings = rule.Analyze(root, "Sample.cs", allowTruncate: true);
        Assert.Equal(2, allowTruncateFindings.Count);
    }

    [Fact]
    public void Sql004_FlagsPrematureMaterialization_AndAllowsNormalOrder()
    {
        const string source = """
        public class Sample
        {
            public async Task TestAsync(IQueryable<User> users)
            {
                var bad1 = users.ToList().Where(u => u.IsActive);
                var bad2 = users.ToArrayAsync().OrderBy(u => u.Id);
                var bad3 = (await users.ToListAsync()).Where(u => u.IsActive);
                var good = users.Where(u => u.IsActive).ToListAsync();
            }
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new Sql004PrematureMaterializationRule();

        var findings = rule.Analyze(root, "Sample.cs");
        Assert.Equal(3, findings.Count);
        Assert.All(findings, f => Assert.Equal("SQL004", f.Rule));
    }

    [Fact]
    public void Sql005_FlagsSyncDbCallsInAsyncMethods_AndIgnoresInMemoryCollections()
    {
        const string source = """
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;

        public class Sample
        {
            private readonly AppDbContext _context = null!;

            public async Task BadAsync(List<int> inMemoryItems)
            {
                var users = _context.Users.ToList();
                var first = _context.Users.AsNoTracking().FirstOrDefault();
                _context.SaveChanges();

                // In-memory коллекция и локальный кэш/трекер EF Core — не должно срабатывать
                var local = inMemoryItems.ToList();
                var cached = _context.Analyses.Local.FirstOrDefault();
                var tracked = _context.ChangeTracker.Entries<Commit>().ToList();
                await Task.CompletedTask;
            }

            public void SyncMethod()
            {
                var users = _context.Users.ToList();
                _context.SaveChanges();
            }
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new Sql005SyncDbCallInAsyncRule();

        var findings = rule.Analyze(root, "Sample.cs");
        Assert.Equal(3, findings.Count);
        Assert.All(findings, f => Assert.Equal("SQL005", f.Rule));
    }

    [Fact]
    public void Sql006_FlagsSaveChangesInLoop_AndAllowsAfterLoop()
    {
        const string source = """
        using System.Threading.Tasks;

        public class Sample
        {
            public async Task BadLoopAsync(AppDbContext context, int[] ids)
            {
                foreach (var id in ids)
                {
                    await context.SaveChangesAsync();
                }

                for (var i = 0; i < 3; i++)
                {
                    context.SaveChanges();
                }
            }

            public async Task GoodBatchAsync(AppDbContext context, int[] ids)
            {
                foreach (var id in ids)
                {
                    context.Add(id);
                }
                await context.SaveChangesAsync();
            }
        }
        """;

        var root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var rule = new Sql006SaveChangesInLoopRule();

        var findings = rule.Analyze(root, "Sample.cs");
        Assert.Equal(2, findings.Count);
        Assert.All(findings, f => Assert.Equal("SQL006", f.Rule));
    }

    [Fact]
    public async Task SqlAnalyzer_RespectsDisabledRuleCodesAndConfigurations()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "netscope-sql-b2-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(tempDir, "Sample.cs"),
                """
                using System.Threading.Tasks;
                public class Sample
                {
                    public async Task RunAsync(AppDbContext _context)
                    {
                        _context.Database.ExecuteSqlRaw("TRUNCATE TABLE Logs");
                        foreach (var x in new[] { 1, 2 })
                        {
                            await _context.SaveChangesAsync();
                        }
                    }
                }
                """);

            var analyzer = new SqlAnalyzer();
            var context = new AnalyzerContext
            {
                RepositoryPath = tempDir,
                CommitHash = "abcdef1",
                DisabledRuleCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "SQL006" },
                RuleConfigurations = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
                {
                    ["SQL003"] = JsonSerializer.SerializeToElement(new { allowTruncate = true })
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
