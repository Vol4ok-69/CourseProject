using System.Text.Json;
using NetScope.Analyzers.DatabaseAnalyzer.Runner.Contracts;
using NetScope.Analyzers.DatabaseAnalyzer.Runner.Rules;

namespace NetScope.Analyzers.DatabaseAnalyzer.Runner.Tests;

public sealed class ExpandedDatabaseRulesTests
{
    private readonly DatabaseRulesEngine _engine = new();

    private static AnalysisInputContract CreateInput(params EntityDto[] entities)
    {
        return new AnalysisInputContract
        {
            SchemaVersion = "1.0",
            AnalysisId = 100,
            ExecutionToken = Guid.NewGuid(),
            CreatedAtUtc = DateTimeOffset.UtcNow,
            MetadataCapabilities = ["CoreRelational"],
            Configuration = new ConfigurationDto
            {
                EnabledRules = ["DB06", "DB07", "DB08"],
                MaxFindings = 1000
            },
            Metadata = new MetadataDto
            {
                DbContexts =
                [
                    new DbContextDto
                    {
                        Name = "AppDbContext",
                        ContextId = "AppDbContext",
                        Entities = [.. entities]
                    }
                ]
            }
        };
    }

    [Fact]
    public void DB06_FlagsUnboundedStrings_RespectsMaxLengthAndIgnorePropertyNames()
    {
        var input = CreateInput(new EntityDto
        {
            Name = "Article",
            TableName = "Articles",
            MappingType = "Table",
            KeyType = "PrimaryKey",
            Properties =
            [
                new PropertyDto { Name = "Id", ColumnName = "Id", ClrTypeName = "int", IsPrimaryKey = true, IsRequired = true },
                new PropertyDto { Name = "Title", ColumnName = "Title", ClrTypeName = "string" },
                new PropertyDto { Name = "Slug", ColumnName = "Slug", ClrTypeName = "string?", MaxLength = 128 },
                new PropertyDto { Name = "Description", ColumnName = "Description", ClrTypeName = "string" },
                new PropertyDto { Name = "Notes", ColumnName = "Notes", ClrTypeName = "string" }
            ]
        });

        // По умолчанию: Description игнорируется, Title и Notes дают DB06 (2 шт.)
        var defaultOutput = _engine.Evaluate(input);
        Assert.Equal(2, defaultOutput.Findings.Count);
        Assert.All(defaultOutput.Findings, f =>
        {
            Assert.Equal("DB06", f.RuleId);
            Assert.Equal("Info", f.Severity);
        });

        // Переопределяем ignorePropertyNames: игнорируем Notes, проверяем Title и Description
        input.Configuration.RuleConfigurations = new Dictionary<string, JsonElement>
        {
            ["DB06"] = JsonSerializer.SerializeToElement(new { ignorePropertyNames = new[] { "Notes" } })
        };

        var customOutput = _engine.Evaluate(input);
        Assert.Equal(2, customOutput.Findings.Count);
        Assert.Contains(customOutput.Findings, f => f.Message.Contains("Article.Title", StringComparison.Ordinal));
        Assert.Contains(customOutput.Findings, f => f.Message.Contains("Article.Description", StringComparison.Ordinal));
    }

    [Fact]
    public void DB07_DetectsCascadeDelete_RespectsOnlyExplicitCascadeAndIgnoreEntities()
    {
        var order = new EntityDto
        {
            Name = "Order",
            TableName = "Orders",
            MappingType = "Table",
            KeyType = "PrimaryKey",
            Properties =
            [
                new PropertyDto { Name = "Id", ColumnName = "Id", ClrTypeName = "int", IsPrimaryKey = true, IsRequired = true },
                new PropertyDto { Name = "UserId", ColumnName = "UserId", ClrTypeName = "int", IsRequired = true },
                new PropertyDto { Name = "CategoryId", ColumnName = "CategoryId", ClrTypeName = "int", IsRequired = true }
            ],
            ForeignKeys =
            [
                new ForeignKeyDto
                {
                    PrincipalEntityName = "User",
                    Properties = ["UserId"],
                    DeleteBehavior = "Cascade",
                    IsExplicitDeleteBehavior = true
                },
                new ForeignKeyDto
                {
                    PrincipalEntityName = "Category",
                    Properties = ["CategoryId"],
                    DeleteBehavior = null,
                    IsExplicitDeleteBehavior = false
                }
            ]
        };

        var input = CreateInput(order);

        // По умолчанию onlyExplicitCascade = false -> срабатывают оба (явный и неявный обязательный FK)
        var defaultOutput = _engine.Evaluate(input);
        Assert.Equal(2, defaultOutput.Findings.Count);
        Assert.All(defaultOutput.Findings, f =>
        {
            Assert.Equal("DB07", f.RuleId);
            Assert.Equal("Info", f.Severity);
        });

        // onlyExplicitCascade = true -> только UserId
        input.Configuration.RuleConfigurations = new Dictionary<string, JsonElement>
        {
            ["DB07"] = JsonSerializer.SerializeToElement(new { onlyExplicitCascade = true })
        };
        var explicitOnlyOutput = _engine.Evaluate(input);
        var single = Assert.Single(explicitOnlyOutput.Findings);
        Assert.Contains("UserId", single.Message, StringComparison.Ordinal);

        // ignoreEntities = ["User"] -> пропускает FK к User
        input.Configuration.RuleConfigurations["DB07"] =
            JsonSerializer.SerializeToElement(new { onlyExplicitCascade = true, ignoreEntities = new[] { "User" } });
        var ignoredOutput = _engine.Evaluate(input);
        Assert.Empty(ignoredOutput.Findings);
    }

    [Fact]
    public void DB08_DetectsForeignKeyTypeMismatch_AndAllowsNullableMatch()
    {
        var user = new EntityDto
        {
            Name = "User",
            TableName = "Users",
            MappingType = "Table",
            KeyType = "PrimaryKey",
            Properties =
            [
                new PropertyDto { Name = "Id", ColumnName = "Id", ClrTypeName = "int", IsPrimaryKey = true, IsRequired = true }
            ],
            Keys = [new KeyDto { Properties = ["Id"], IsPrimaryKey = true }]
        };

        var validOrder = new EntityDto
        {
            Name = "ValidOrder",
            TableName = "ValidOrders",
            MappingType = "Table",
            KeyType = "PrimaryKey",
            Properties =
            [
                new PropertyDto { Name = "Id", ColumnName = "Id", ClrTypeName = "int", IsPrimaryKey = true, IsRequired = true },
                new PropertyDto { Name = "UserId", ColumnName = "UserId", ClrTypeName = "int?", IsRequired = false }
            ],
            ForeignKeys =
            [
                new ForeignKeyDto
                {
                    PrincipalEntityName = "User",
                    Properties = ["UserId"],
                    PrincipalProperties = ["Id"],
                    DeleteBehavior = "Restrict",
                    IsExplicitDeleteBehavior = true
                }
            ]
        };

        var brokenOrder = new EntityDto
        {
            Name = "BrokenOrder",
            TableName = "BrokenOrders",
            MappingType = "Table",
            KeyType = "PrimaryKey",
            Properties =
            [
                new PropertyDto { Name = "Id", ColumnName = "Id", ClrTypeName = "int", IsPrimaryKey = true, IsRequired = true },
                new PropertyDto { Name = "UserId", ColumnName = "UserId", ClrTypeName = "long", IsRequired = true }
            ],
            ForeignKeys =
            [
                new ForeignKeyDto
                {
                    PrincipalEntityName = "User",
                    Properties = ["UserId"],
                    PrincipalProperties = ["Id"],
                    DeleteBehavior = "Restrict",
                    IsExplicitDeleteBehavior = true
                }
            ]
        };

        var input = CreateInput(user, validOrder, brokenOrder);
        var output = _engine.Evaluate(input);

        var finding = Assert.Single(output.Findings);
        Assert.Equal("DB08", finding.RuleId);
        Assert.Equal("Error", finding.Severity);
        Assert.Equal("BrokenOrder", finding.TargetEntityName);
        Assert.Contains("BrokenOrder.UserId", finding.Message, StringComparison.Ordinal);
    }
}
