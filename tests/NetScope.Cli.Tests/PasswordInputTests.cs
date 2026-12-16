using NetScope.Cli.Security;
using Xunit;

namespace NetScope.Cli.Tests;

public sealed class PasswordInputTests
{
    [Theory]
    [InlineData("SimplePass123!", "SimplePass123!")]
    [InlineData("ПарольКириллица123!\r\n", "ПарольКириллица123!")]
    [InlineData("  sp$cial\"'\\pass  \r\n", "  sp$cial\"'\\pass  ")]
    public void ReadPassword_FromStdin_PreservesCharactersAndTrimsOnlyLineEndings(
        string rawInput,
        string expectedPassword)
    {
        using var reader = new StringReader(rawInput);

        var result = PasswordInput.ReadPassword(
            fromStdin: true,
            stdinReader: reader);

        Assert.True(result.IsSuccess);
        Assert.Equal(expectedPassword, result.Password);
    }

    [Fact]
    public void ReadPassword_FromStdin_EmptyInput_ReturnsFailure()
    {
        using var reader = new StringReader("\r\n");

        var result = PasswordInput.ReadPassword(
            fromStdin: true,
            stdinReader: reader);

        Assert.False(result.IsSuccess);
        Assert.NotNull(result.ErrorMessage);
    }
}
