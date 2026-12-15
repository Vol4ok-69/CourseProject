using System.Text;
using NetScope.Bot.Commands;

namespace NetScope.Bot.Tests;

public sealed class BotCallbackDataTests
{
    [Fact]
    public void BuildAndTryParse_AllActions_RoundTripAndFitTelegramLimit()
    {
        var cases = new (string Raw, BotCallbackData Expected)[]
        {
            (BotCallbackData.Menu(), new BotCallbackData(BotCallbackAction.Menu)),
            (BotCallbackData.Help(), new BotCallbackData(BotCallbackAction.Help)),
            (BotCallbackData.Projects(3), new BotCallbackData(BotCallbackAction.Projects, Page: 3)),
            (BotCallbackData.Project(42), new BotCallbackData(BotCallbackAction.Project, ProjectId: 42)),
            (BotCallbackData.Analyses(42, 2), new BotCallbackData(BotCallbackAction.Analyses, ProjectId: 42, Page: 2)),
            (BotCallbackData.Analysis(42, 108), new BotCallbackData(BotCallbackAction.Analysis, ProjectId: 42, AnalysisId: 108)),
            (BotCallbackData.Latest(42), new BotCallbackData(BotCallbackAction.Latest, ProjectId: 42)),
            (BotCallbackData.RunAnalysis(42), new BotCallbackData(BotCallbackAction.RunAnalysis, ProjectId: 42)),
            (BotCallbackData.UnlinkAsk(), new BotCallbackData(BotCallbackAction.UnlinkAsk)),
            (BotCallbackData.UnlinkConfirm(), new BotCallbackData(BotCallbackAction.UnlinkConfirm)),
            (BotCallbackData.UnlinkCancel(), new BotCallbackData(BotCallbackAction.UnlinkCancel))
        };

        foreach (var (raw, expected) in cases)
        {
            Assert.True(Encoding.UTF8.GetByteCount(raw) <= BotCallbackData.MaxTelegramCallbackBytes);
            var parsed = BotCallbackData.TryParse(raw);
            Assert.Equal(expected, parsed);
        }
    }

    [Fact]
    public void MaxIntIds_StillFitWithin64ByteTelegramLimit()
    {
        var raw = BotCallbackData.Analysis(int.MaxValue, int.MaxValue);
        Assert.True(Encoding.UTF8.GetByteCount(raw) <= BotCallbackData.MaxTelegramCallbackBytes);
        Assert.Equal(
            new BotCallbackData(BotCallbackAction.Analysis, ProjectId: int.MaxValue, AnalysisId: int.MaxValue),
            BotCallbackData.TryParse(raw));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("unknown")]
    [InlineData("proj:0")]
    [InlineData("proj:-5")]
    [InlineData("projs:0")]
    [InlineData("anls:1")]
    [InlineData("anls:1:0")]
    [InlineData("anl:1:abc")]
    [InlineData("unlink:maybe")]
    public void TryParse_InvalidData_ReturnsNull(string? rawData)
    {
        Assert.Null(BotCallbackData.TryParse(rawData));
    }

    [Fact]
    public void TryParse_Over64Bytes_ReturnsNull()
    {
        var oversized = "menu:" + new string('a', 70);
        Assert.Null(BotCallbackData.TryParse(oversized));
    }
}
