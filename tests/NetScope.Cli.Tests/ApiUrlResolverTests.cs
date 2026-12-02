using NetScope.Cli.Api.Http;
using Xunit;

namespace NetScope.Cli.Tests;

public sealed class ApiUrlResolverTests
{
    [Theory]
    [InlineData("https://example.test", "https://example.test/")]
    [InlineData("https://example.test/", "https://example.test/")]
    [InlineData("https://example.test/gateway", "https://example.test/gateway/")]
    [InlineData("https://example.test/gateway/", "https://example.test/gateway/")]
    [InlineData("https://example.test:8443/gateway", "https://example.test:8443/gateway/")]
    [InlineData("http://localhost:5000", "http://localhost:5000/")]
    public void TryResolve_ValidUrls_NormalizesTrailingSlash(string input, string expected)
    {
        var ok = ApiUrlResolver.TryResolve(input, out var uri, out var error);

        Assert.True(ok);
        Assert.Null(error);
        Assert.NotNull(uri);
        Assert.Equal(expected, uri.AbsoluteUri);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("/relative/path")]
    [InlineData("ftp://example.test")]
    [InlineData("https://user:pass@example.test")]
    [InlineData("https://example.test?foo=bar")]
    [InlineData("https://example.test#frag")]
    public void TryResolve_InvalidUrls_ReturnsFalse(string? input)
    {
        var ok = ApiUrlResolver.TryResolve(input, out var uri, out var error);

        Assert.False(ok);
        Assert.Null(uri);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}
