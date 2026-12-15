using NetScope.Backend.Application.Analyzers;
using System.Text.Json;
using Xunit;

namespace NetScope.Backend.Tests.Analyzers;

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

    [Fact]
    public void GetDefaultConfiguration_ReturnsExpectedDefaultsForExpandedCSharpRules()
    {
        Assert.True(RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP003")!.Value.GetProperty("ignoreEventHandlers").GetBoolean());
        Assert.True(RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP004")!.Value.GetProperty("onlyInsideAsyncMethods").GetBoolean());
        Assert.True(RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP004")!.Value.GetProperty("allowInMain").GetBoolean());
        Assert.False(RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP005")!.Value.GetProperty("allowCommentOnly").GetBoolean());
        Assert.Equal(4, RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP006")!.Value.GetProperty("maxDepth").GetInt32());
        Assert.Equal(15, RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP007")!.Value.GetProperty("maxComplexity").GetInt32());
        Assert.Equal(6, RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP008")!.Value.GetProperty("maxParameters").GetInt32());
        Assert.False(RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP009")!.Value.GetProperty("includeWarnings").GetBoolean());

        var cs010 = RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP010")!.Value.GetProperty("enabledDiagnosticIds");
        Assert.Equal(5, cs010.GetArrayLength());

        Assert.Equal(12, RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP011")!.Value.GetProperty("targetCSharpVersion").GetInt32());
        Assert.Equal(7, RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP012")!.Value.GetProperty("maxDependencies").GetInt32());
        Assert.True(RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP013")!.Value.GetProperty("ignorePrivateMethods").GetBoolean());
        Assert.False(RuleConfigurationCatalog.GetDefaultConfiguration("CSHARP013")!.Value.GetProperty("ignoreInterfaces").GetBoolean());
    }

    [Fact]
    public void TypedDefaultHelpers_ReturnExpectedValuesAndThrowOnInvalidLookup()
    {
        Assert.Equal(800, RuleConfigurationCatalog.GetDefaultInt("CSHARP001", "maxLines"));
        Assert.True(RuleConfigurationCatalog.GetDefaultBool("CSHARP001", "ignoreBlankAndComments"));
        Assert.Equal(
            ["CS0161", "CS0162", "CS0168", "CS0219", "CS1998"],
            RuleConfigurationCatalog.GetDefaultStringArray("CSHARP010", "enabledDiagnosticIds"));
        Assert.Empty(RuleConfigurationCatalog.GetDefaultStringArray("SEC001", "excludedPaths"));

        Assert.Throws<KeyNotFoundException>(() => RuleConfigurationCatalog.GetDefaultInt("UNKNOWN_RULE", "maxLines"));
        Assert.Throws<KeyNotFoundException>(() => RuleConfigurationCatalog.GetDefaultInt("CSHARP001", "unknownKey"));
        Assert.Throws<InvalidOperationException>(() => RuleConfigurationCatalog.GetDefaultBool("CSHARP001", "maxLines"));
    }

    [Fact]
    public void ValidateAndNormalize_RejectsOutOfRangeDepthAndCSharpVersion()
    {
        var badDepth = RuleConfigurationCatalog.ValidateAndNormalize(
            "CSHARP006",
            JsonSerializer.SerializeToElement(new { maxDepth = 1 }));
        Assert.False(badDepth.IsValid);

        var badCSharpVersion = RuleConfigurationCatalog.ValidateAndNormalize(
            "CSHARP011",
            JsonSerializer.SerializeToElement(new { targetCSharpVersion = 10 }));
        Assert.False(badCSharpVersion.IsValid);
    }

    [Fact]
    public void GetDefaultConfiguration_ReturnsExpectedDefaultsForStageB2SecurityAndSqlRules()
    {
        Assert.False(RuleConfigurationCatalog.GetDefaultConfiguration("SEC007")!.Value.GetProperty("ignoreConstantFileName").GetBoolean());
        Assert.Equal(7, RuleConfigurationCatalog.GetDefaultConfiguration("SEC008")!.Value.GetProperty("sensitiveKeywords").GetArrayLength());
        Assert.Equal(6, RuleConfigurationCatalog.GetDefaultConfiguration("SEC009")!.Value.GetProperty("allowedHosts").GetArrayLength());

        Assert.False(RuleConfigurationCatalog.GetDefaultConfiguration("SQL003")!.Value.GetProperty("allowTruncate").GetBoolean());
        Assert.Equal(9, RuleConfigurationCatalog.GetDefaultConfiguration("SQL005")!.Value.GetProperty("methodNames").GetArrayLength());

        // Непараметризуемые правила
        Assert.Null(RuleConfigurationCatalog.GetDefaultConfiguration("SEC006"));
        Assert.Null(RuleConfigurationCatalog.GetDefaultConfiguration("SQL004"));
        Assert.Null(RuleConfigurationCatalog.GetDefaultConfiguration("SQL006"));

        var rejectSec006 = RuleConfigurationCatalog.ValidateAndNormalize(
            "SEC006",
            JsonSerializer.SerializeToElement(new { any = true }));
        Assert.False(rejectSec006.IsValid);
    }

    [Fact]
    public void GetDefaultConfiguration_ReturnsExpectedDefaultsForStageB3DatabaseRules()
    {
        Assert.Equal(7, RuleConfigurationCatalog.GetDefaultConfiguration("DB06")!.Value.GetProperty("ignorePropertyNames").GetArrayLength());
        Assert.False(RuleConfigurationCatalog.GetDefaultConfiguration("DB07")!.Value.GetProperty("onlyExplicitCascade").GetBoolean());
        Assert.Equal(0, RuleConfigurationCatalog.GetDefaultConfiguration("DB07")!.Value.GetProperty("ignoreEntities").GetArrayLength());
        Assert.Null(RuleConfigurationCatalog.GetDefaultConfiguration("DB08"));

        var rejectDb08 = RuleConfigurationCatalog.ValidateAndNormalize(
            "DB08",
            JsonSerializer.SerializeToElement(new { any = true }));
        Assert.False(rejectDb08.IsValid);
    }
}
