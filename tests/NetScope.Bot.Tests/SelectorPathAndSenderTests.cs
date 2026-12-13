using System.Text;
using NetScope.Bot.Api;
using NetScope.Bot.Configuration;
using NetScope.Bot.Telegram;

namespace NetScope.Bot.Tests;

public sealed class SelectorPathAndSenderTests
{
    [Fact]
    public void SelectorPath_Encode_LeavesPositiveNumericIdUnchanged()
    {
        Assert.Equal("42", SelectorPath.Encode("42"));
        Assert.Equal("123", SelectorPath.Encode("  123  "));
    }

    [Theory]
    [InlineData("My Project")]
    [InlineData("org/repo")]
    [InlineData("Мой проект")]
    public void SelectorPath_Encode_EncodesNonNumericSelectorsAsBase64Url(string selector)
    {
        var encoded = SelectorPath.Encode(selector);

        Assert.StartsWith("sel_", encoded, StringComparison.Ordinal);
        Assert.DoesNotContain('=', encoded);
        Assert.DoesNotContain('+', encoded);
        Assert.DoesNotContain('/', encoded);

        var payload = encoded["sel_".Length..].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
        Assert.Equal(selector, decoded);
    }

    [Fact]
    public void SplitMessage_ShortText_ReturnsSingleChunk()
    {
        var chunks = TelegramMessageSender.SplitMessage("Hello, NetScope!");
        Assert.Single(chunks);
        Assert.Equal("Hello, NetScope!", chunks[0]);
    }

    [Fact]
    public void SplitMessage_LongTextWithNewlines_SplitsOnNewlineWithinLimit()
    {
        var line = new string('a', 100);
        var text = string.Join('\n', Enumerable.Repeat(line, 50)); // 5049 chars

        var chunks = TelegramMessageSender.SplitMessage(text, 4096);

        Assert.True(chunks.Count >= 2);
        Assert.All(chunks, chunk => Assert.True(chunk.Length <= 4096));
        Assert.Equal(text, string.Join('\n', chunks));
    }

    [Fact]
    public void SplitMessage_LongTextWithoutNewlines_SplitsStrictlyAtMaxLength()
    {
        var text = new string('x', 9000);

        var chunks = TelegramMessageSender.SplitMessage(text, 4096);

        Assert.Equal(3, chunks.Count);
        Assert.Equal(4096, chunks[0].Length);
        Assert.Equal(4096, chunks[1].Length);
        Assert.Equal(808, chunks[2].Length);
        Assert.Equal(text, string.Concat(chunks));
    }

    [Fact]
    public void BotClientOptions_RejectsWhitespaceSecretValues_AndDefaultsWhitespaceBaseUrl()
    {
        Assert.Throws<InvalidOperationException>(() =>
            BotClientOptions.CreateAndValidate("", "http://backend:8080", "key", 30, 5, 20));
        Assert.Throws<InvalidOperationException>(() =>
            BotClientOptions.CreateAndValidate("token", "http://backend:8080", "  ", 30, 5, 20));

        var options = BotClientOptions.CreateAndValidate("token", "   ", "key", 30, 5, 20);
        Assert.Equal(new Uri("http://localhost:5000/"), options.BackendBaseUrl);
    }
}
