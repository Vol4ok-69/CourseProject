using System.Text.Json;
using NetScope.Backend.Application.Analyzers;
using NetScope.Analyzers.DatabaseAnalyzer.Roslyn;
using NetScope.Analyzers.DatabaseAnalyzer.Runner;
using Moq;
using AppLeaseGuard = NetScope.Backend.Application.Interfaces.IAnalysisLeaseGuard;

namespace NetScope.Analyzers.DatabaseAnalyzer.Tests;

public sealed class ExpandedMetadataAndConfigurationTests
{
    [Fact]
    public async Task RoslynExtractor_ExtractsMaxLengthWithFluentPriority_ClrTypes_AndExplicitDeleteBehavior()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"netscope-db-meta-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            const string source = """
                using System.ComponentModel.DataAnnotations;
                using Microsoft.EntityFrameworkCore;

                namespace SampleApp;

                public class User
                {
                    public int Id { get; set; }

                    [MaxLength(50)]
                    public string Name { get; set; } = string.Empty;

                    [StringLength(120)]
                    public string Email { get; set; } = string.Empty;

                    public string? Bio { get; set; }
                }

                public class Order
                {
                    public int Id { get; set; }
                    public int UserId { get; set; }
                    public User User { get; set; } = null!;
                }

                public class AppDbContext : DbContext
                {
                    public DbSet<User> Users => Set<User>();
                    public DbSet<Order> Orders => Set<Order>();

                    protected override void OnModelCreating(ModelBuilder modelBuilder)
                    {
                        modelBuilder.Entity<User>()
                            .Property(u => u.Name)
                            .HasMaxLength(200);

                        modelBuilder.Entity<Order>()
                            .HasOne(o => o.User)
                            .WithMany()
                            .HasForeignKey(o => o.UserId)
                            .OnDelete(DeleteBehavior.Cascade);
                    }
                }
                """;

            await File.WriteAllTextAsync(Path.Combine(tempDir, "Models.cs"), source);

            var extractor = new RoslynMetadataExtractor();
            var extraction = await extractor.ExtractAsync(tempDir);

            var doc = DatabaseContainerRunner.BuildInputDocument(
                extraction,
                analysisId: 7,
                executionToken: Guid.NewGuid());

            var dbContext = Assert.Single(doc.Metadata.DbContexts);
            var userEntity = dbContext.Entities.Single(e => e.Name == "User");
            var orderEntity = dbContext.Entities.Single(e => e.Name == "Order");

            var nameProp = userEntity.Properties.Single(p => p.Name == "Name");
            var emailProp = userEntity.Properties.Single(p => p.Name == "Email");
            var bioProp = userEntity.Properties.Single(p => p.Name == "Bio");

            Assert.Equal(200, nameProp.MaxLength); // Fluent API имеет приоритет над [MaxLength(50)]
            Assert.Equal(120, emailProp.MaxLength);
            Assert.Null(bioProp.MaxLength);
            Assert.Equal("string", nameProp.ClrTypeName);
            Assert.Equal("string?", bioProp.ClrTypeName);

            var fk = Assert.Single(orderEntity.ForeignKeys);
            Assert.Equal("Cascade", fk.DeleteBehavior);
            Assert.True(fk.IsExplicitDeleteBehavior);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task DatabaseAnalyzer_ForwardsDisabledRuleCodesAndRuleConfigurationsToRunner()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"netscope-db-cfg-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            await File.WriteAllTextAsync(Path.Combine(tempDir, "Context.cs"), """
                using Microsoft.EntityFrameworkCore;
                public class Item { public int Id { get; set; } }
                public class TestDbContext : DbContext { public DbSet<Item> Items => Set<Item>(); }
                """);

            IReadOnlyList<string>? capturedEnabledRules = null;
            IReadOnlyDictionary<string, JsonElement>? capturedConfigs = null;

            var runnerMock = new Mock<IDatabaseContainerRunner>();
            runnerMock
                .Setup(r => r.RunAnalysisAsync(
                    It.IsAny<RoslynModelExtractionResult>(),
                    It.IsAny<int>(),
                    It.IsAny<Guid>(),
                    It.IsAny<AppLeaseGuard>(),
                    It.IsAny<IReadOnlyList<string>?>(),
                    It.IsAny<IReadOnlyDictionary<string, JsonElement>?>(),
                    It.IsAny<CancellationToken>()))
                .Callback<RoslynModelExtractionResult, int, Guid, AppLeaseGuard, IReadOnlyList<string>?, IReadOnlyDictionary<string, JsonElement>?, CancellationToken>(
                    (_, _, _, _, enabled, configs, _) =>
                    {
                        capturedEnabledRules = enabled;
                        capturedConfigs = configs;
                    })
                .ReturnsAsync(new ContainerAnalysisResult { Status = "Success" });

            var leaseGuard = new Mock<AppLeaseGuard>();
            var analyzer = new DatabaseAnalyzer(new RoslynMetadataExtractor())
            {
                ContainerRunner = runnerMock.Object
            };

            var context = new AnalyzerContext
            {
                RepositoryPath = tempDir,
                AnalysisId = 15,
                ExecutionToken = Guid.NewGuid(),
                LeaseGuard = leaseGuard.Object,
                DisabledRuleCodes = new HashSet<string>(["DB06"], StringComparer.OrdinalIgnoreCase),
                RuleConfigurations = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
                {
                    ["DB07"] = JsonSerializer.SerializeToElement(new { onlyExplicitCascade = true })
                }
            };

            await analyzer.AnalyzeAsync(context);

            Assert.NotNull(capturedEnabledRules);
            Assert.DoesNotContain("DB06", capturedEnabledRules);
            Assert.Contains("DB07", capturedEnabledRules);
            Assert.Contains("DB08", capturedEnabledRules);

            Assert.NotNull(capturedConfigs);
            Assert.True(capturedConfigs.ContainsKey("DB07"));
            Assert.True(capturedConfigs["DB07"].GetProperty("onlyExplicitCascade").GetBoolean());
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
