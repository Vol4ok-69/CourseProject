using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace NetScope.Backend.Tests;

public class DomainLookupSchemaTests
{
    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"LookupSchemaTests_{Guid.NewGuid()}")
            .Options;

        return new AppDbContext(options);
    }

    [Fact]
    public void Model_HasExpectedForeignKeysToLookupTables()
    {
        using var context = CreateInMemoryContext();
        var model = context.Model;

        AssertForeignKeyExists(model, typeof(Analysis), "Status", typeof(AnalysisStatusLookup));
        AssertForeignKeyExists(model, typeof(AnalysisRule), "AnalyzerType", typeof(AnalyzerTypeLookup));
        AssertForeignKeyExists(model, typeof(AnalysisRule), "DefaultSeverity", typeof(SeverityLookup));
        AssertForeignKeyExists(model, typeof(AnalysisResult), "Severity", typeof(SeverityLookup));
        AssertForeignKeyExists(model, typeof(ProjectRuleSetting), "SeverityOverride", typeof(SeverityLookup));
    }

    [Fact]
    public void Model_LookupSeedDataMatchesDomainEnums1To1()
    {
        using var context = CreateInMemoryContext();
        var model = context.GetService<IDesignTimeModel>().Model;

        AssertLookupSeedMatchesEnum<AnalysisStatusLookup, AnalysisStatus>(model);
        AssertLookupSeedMatchesEnum<AnalyzerTypeLookup, AnalyzerType>(model);
        AssertLookupSeedMatchesEnum<SeverityLookup, Severity>(model);
    }

    private static void AssertForeignKeyExists(
        IModel model,
        Type dependentClrType,
        string foreignKeyPropertyName,
        Type principalClrType)
    {
        var entityType = model.FindEntityType(dependentClrType);
        Assert.NotNull(entityType);

        var matchingFk = entityType.GetForeignKeys().FirstOrDefault(fk =>
            fk.PrincipalEntityType.ClrType == principalClrType &&
            fk.Properties.Count == 1 &&
            fk.Properties[0].Name == foreignKeyPropertyName);

        Assert.NotNull(matchingFk);
        Assert.Equal(DeleteBehavior.Restrict, matchingFk.DeleteBehavior);
    }

    private static void AssertLookupSeedMatchesEnum<TLookup, TEnum>(IModel model)
        where TLookup : class
        where TEnum : struct, Enum
    {
        var entityType = model.FindEntityType(typeof(TLookup));
        Assert.NotNull(entityType);

        var seedRows = entityType.GetSeedData().ToList();
        var expectedValues = Enum.GetValues<TEnum>();

        Assert.Equal(expectedValues.Length, seedRows.Count);

        foreach (var enumValue in expectedValues)
        {
            var matchingRow = seedRows.FirstOrDefault(row =>
                row.TryGetValue("Id", out var idObj) &&
                idObj is TEnum idEnum &&
                EqualityComparer<TEnum>.Default.Equals(idEnum, enumValue));

            Assert.NotNull(matchingRow);
            Assert.True(matchingRow.TryGetValue("Code", out var codeObj));
            Assert.Equal(enumValue.ToString(), codeObj as string);
        }
    }
}
