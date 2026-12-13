using Application.Analyzers;
using System.Text.Json;
using Xunit;

namespace Backend.Tests.Analyzers;

public class RuleConfigurationCatalogTests
{
    [Fact]
    public void GetDefaultConfiguration_ReturnsExpectedDefaults()
    {
        var csharp001 = RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP001");
        Assert.NotNull(csharp001);
        Assert.Equal(800, csharp001.Value.GetProperty("maxLines").GetInt32());
        Assert.True(csharp001.Value.GetProperty("ignoreBlankAndComments").GetBoolean());
        Assert.True(csharp001.Value.GetProperty("ignoreGeneratedFiles").GetBoolean());

        var csharp002 = RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP002");
        Assert.NotNull(csharp002);
        Assert.Equal(90, csharp002.Value.GetProperty("maxLines").GetInt32());
        Assert.True(csharp002.Value.GetProperty("ignoreBlankAndComments").GetBoolean());

        var sec001 = RuleConfigurationCatalog.GetDefaultConfiguration("SEC001");
        Assert.NotNull(sec001);
        Assert.Equal(0, sec001.Value.GetProperty("additionalPlaceholders").GetArrayLength());
        Assert.Equal(0, sec001.Value.GetProperty("excludedPaths").GetArrayLength());

        Assert.Null(RuleConfigurationCatalog.GetDefaultConfiguration("DB01"));
    }

    [Fact]
    public void GetEffectiveConfiguration_MergesOverridesOntoDefaults()
    {
        var effective = RuleConfigurationCatalog.GetEffectiveConfiguration(
            "CSHARP001",
            """{"maxLines":1200}""");

        Assert.NotNull(effective);
        Assert.Equal(1200, effective.Value.GetProperty("maxLines").GetInt32());
        Assert.True(effective.Value.GetProperty("ignoreBlankAndComments").GetBoolean());
        Assert.True(effective.Value.GetProperty("ignoreGeneratedFiles").GetBoolean());
    }

    [Fact]
    public void ValidateAndNormalize_RejectsUnknownKeysOutOfRangeAndWrongTypes()
    {
        var unknownKey = RuleConfigurationCatalog.ValidateAndNormalize(
            "CSHARP001",
            JsonSerializer.SerializeToElement(new { foo = 123 }));
        Assert.False(unknownKey.IsValid);
        Assert.True(unknownKey.Errors.ContainsKey("configuration.foo"));

        var outOfRange = RuleConfigurationCatalog.ValidateAndNormalize(
            "CSHARP001",
            JsonSerializer.SerializeToElement(new { maxLines = 10 }));
        Assert.False(outOfRange.IsValid);
        Assert.True(outOfRange.Errors.ContainsKey("configuration.maxLines"));

        var wrongType = RuleConfigurationCatalog.ValidateAndNormalize(
            "CSHARP002",
            JsonSerializer.SerializeToElement(new { ignoreBlankAndComments = "yes" }));
        Assert.False(wrongType.IsValid);
        Assert.True(wrongType.Errors.ContainsKey("configuration.ignoreBlankAndComments"));

        var nonObject = RuleConfigurationCatalog.ValidateAndNormalize(
            "CSHARP001",
            JsonSerializer.SerializeToElement(new[] { 1, 2, 3 }));
        Assert.False(nonObject.IsValid);
        Assert.True(nonObject.Errors.ContainsKey("configuration"));

        var nonConfigurable = RuleConfigurationCatalog.ValidateAndNormalize(
            "DB01",
            JsonSerializer.SerializeToElement(new { maxLines = 100 }));
        Assert.False(nonConfigurable.IsValid);
        Assert.True(nonConfigurable.Errors.ContainsKey("configuration"));
    }

    [Fact]
    public void ValidateAndNormalize_AcceptsValidConfigurationAndRejectsEmptyArrayStrings()
    {
        var valid = RuleConfigurationCatalog.ValidateAndNormalize(
            "SEC001",
            JsonSerializer.SerializeToElement(new
            {
                additionalPlaceholders = new[] { "  LOCAL_PLACEHOLDER  " },
                excludedPaths = new[] { "tests/**/*.cs" }
            }));
        Assert.True(valid.IsValid);
        Assert.NotNull(valid.CanonicalJson);
        Assert.Contains("LOCAL_PLACEHOLDER", valid.CanonicalJson);

        var emptyItem = RuleConfigurationCatalog.ValidateAndNormalize(
            "SEC002",
            JsonSerializer.SerializeToElement(new
            {
                excludedPaths = new[] { "   " }
            }));
        Assert.False(emptyItem.IsValid);
        Assert.True(emptyItem.Errors.ContainsKey("configuration.excludedPaths"));
    }
}
