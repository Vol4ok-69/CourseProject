using System.Text.Json.Nodes;
using NetScope.Cli.Commands.System.Config;
using NetScope.Cli.Common;
using NetScope.Cli.Configuration;
using Spectre.Console.Cli;
using Xunit;

namespace NetScope.Cli.Tests;

public sealed class ConfigurationCommandsTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _configPath;
    private readonly CliConfigService _service;

    public ConfigurationCommandsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "netscope-cli-config-tests-" + Guid.NewGuid().ToString("N"));
        _configPath = Path.Combine(_tempDir, "NetScope", "config.json");
        _service = new CliConfigService(() => _configPath);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void PathCommand_OutputsPath_WithoutCreatingFileOrDirectory()
    {
        var cmd = new ConfigPathCommand(_service);
        var (exitCode, stdout, _) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigPathCommandSettings(), CancellationToken.None));

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(_configPath, stdout.Trim());
        Assert.False(File.Exists(_configPath));
        Assert.False(Directory.Exists(Path.GetDirectoryName(_configPath)!));
    }

    [Fact]
    public void ListCommand_WhenFileMissing_OutputsNoticeWithoutCreatingFile()
    {
        var cmd = new ConfigListCommand(_service);
        var (exitCode, stdout, _) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigListCommandSettings(), CancellationToken.None));

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("Конфигурационный файл не создан.", stdout);
        Assert.False(File.Exists(_configPath));
    }

    [Fact]
    public void ListCommand_WhenFilePopulatedAndPartial_ShowsOnlyKnownKeys()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        File.WriteAllText(_configPath, """
            {
              "Api": { "BaseUrl": "https://api.example.com" },
              "SecretToken": "should-not-appear"
            }
            """);

        var cmd = new ConfigListCommand(_service);
        var (exitCode, stdout, _) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigListCommandSettings(), CancellationToken.None));

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("Api.BaseUrl: https://api.example.com", stdout);
        Assert.Contains("Output.Format: (не задано)", stdout);
        Assert.DoesNotContain("SecretToken", stdout);
        Assert.DoesNotContain("should-not-appear", stdout);
    }

    [Fact]
    public void ListCommand_WhenInvalidJson_ReturnsError()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        File.WriteAllText(_configPath, "{ invalid json");

        var cmd = new ConfigListCommand(_service);
        var (exitCode, _, stderr) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigListCommandSettings(), CancellationToken.None));

        Assert.NotEqual(ExitCodes.Success, exitCode);
        Assert.Contains("invalid JSON", stderr);
    }

    [Fact]
    public void ListCommand_WhenFileEmpty_ReturnsError()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        File.WriteAllText(_configPath, string.Empty);

        var cmd = new ConfigListCommand(_service);
        var (exitCode, _, stderr) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigListCommandSettings(), CancellationToken.None));

        Assert.NotEqual(ExitCodes.Success, exitCode);
        Assert.Contains("invalid JSON", stderr);
        Assert.Equal(string.Empty, File.ReadAllText(_configPath));
    }

    [Fact]
    public void ListCommand_WhenKnownSectionIsNotObject_ReturnsError()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        File.WriteAllText(_configPath, """
            {
              "Api": "custom-value",
              "Output": {
                "Format": "table"
              }
            }
            """);

        var cmd = new ConfigListCommand(_service);
        var (exitCode, _, stderr) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigListCommandSettings(), CancellationToken.None));

        Assert.NotEqual(ExitCodes.Success, exitCode);
        Assert.Contains("Api", stderr);
        Assert.Contains("JSON object", stderr);
    }

    [Fact]
    public void ListCommand_WhenKnownPropertyIsNotString_ReturnsError()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        File.WriteAllText(_configPath, """
            {
              "Api": {
                "BaseUrl": 123
              },
              "Output": {
                "Format": "table"
              }
            }
            """);

        var cmd = new ConfigListCommand(_service);
        var (exitCode, _, stderr) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigListCommandSettings(), CancellationToken.None));

        Assert.NotEqual(ExitCodes.Success, exitCode);
        Assert.Contains("Api.BaseUrl", stderr);
        Assert.Contains("string", stderr);
    }

    [Fact]
    public void SetCommand_WhenFileEmpty_DoesNotModifyFile()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        File.WriteAllText(_configPath, string.Empty);

        var cmd = new ConfigSetCommand(_service);
        var (exitCode, _, stderr) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigSetCommandSettings
        {
            Key = "Output.Format",
            Value = "json"
        }, CancellationToken.None));

        Assert.NotEqual(ExitCodes.Success, exitCode);
        Assert.False(string.IsNullOrWhiteSpace(stderr));
        Assert.Equal(string.Empty, File.ReadAllText(_configPath));
    }

    [Fact]
    public void SetCommand_WhenFileWhitespace_DoesNotModifyFile()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        const string whitespace = "  \r\n\t  ";
        File.WriteAllText(_configPath, whitespace);

        var cmd = new ConfigSetCommand(_service);
        var (exitCode, _, stderr) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigSetCommandSettings
        {
            Key = "Output.Format",
            Value = "json"
        }, CancellationToken.None));

        Assert.NotEqual(ExitCodes.Success, exitCode);
        Assert.False(string.IsNullOrWhiteSpace(stderr));
        Assert.Equal(whitespace, File.ReadAllText(_configPath));
    }

    [Theory]
    [InlineData("Api.BaseUrl", "https://api.example.com")]
    [InlineData("api.baseurl", "https://api.example.com")]
    [InlineData("Output.Format", "json")]
    [InlineData("OUTPUT.FORMAT", "json")]
    public void GetCommand_CaseInsensitiveKeys_ReturnsStoredValues(string key, string expected)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        File.WriteAllText(_configPath, """
            {
              "Api": { "BaseUrl": "https://api.example.com" },
              "Output": { "Format": "json" }
            }
            """);

        var cmd = new ConfigGetCommand(_service);
        var (exitCode, stdout, _) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigGetCommandSettings { Key = key }, CancellationToken.None));

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(expected, stdout.Trim());
    }

    [Fact]
    public void GetCommand_MissingValueAndUnknownKey_BehaveCorrectly()
    {
        var cmd = new ConfigGetCommand(_service);

        var (missingCode, missingOut, _) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigGetCommandSettings { Key = "Api.BaseUrl" }, CancellationToken.None));
        Assert.Equal(ExitCodes.Success, missingCode);
        Assert.Contains("не задана", missingOut);

        var (unknownCode, _, unknownErr) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigGetCommandSettings { Key = "Unknown.Key" }, CancellationToken.None));
        Assert.Equal(ExitCodes.InvalidArguments, unknownCode);
        Assert.Contains("Unknown configuration key", unknownErr);
    }

    [Fact]
    public void GetCommand_WhenKnownSectionIsNotObject_ReturnsError()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        File.WriteAllText(_configPath, """
            {
              "Output": ["json"]
            }
            """);

        var cmd = new ConfigGetCommand(_service);
        var (exitCode, _, stderr) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigGetCommandSettings { Key = "Output.Format" }, CancellationToken.None));

        Assert.NotEqual(ExitCodes.Success, exitCode);
        Assert.Contains("Output", stderr);
        Assert.Contains("JSON object", stderr);
    }

    [Fact]
    public void GetCommand_WhenKnownPropertyIsNotString_ReturnsError()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        File.WriteAllText(_configPath, """
            {
              "Api": {
                "BaseUrl": 123
              }
            }
            """);

        var cmd = new ConfigGetCommand(_service);
        var (exitCode, _, stderr) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigGetCommandSettings { Key = "Api.BaseUrl" }, CancellationToken.None));

        Assert.NotEqual(ExitCodes.Success, exitCode);
        Assert.Contains("Api.BaseUrl", stderr);
        Assert.Contains("string", stderr);
    }

    [Fact]
    public void SetCommand_SetsValues_PreservesOtherAndUnknownProperties()
    {
        var cmd = new ConfigSetCommand(_service);

        var (code1, out1, _) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigSetCommandSettings
        {
            Key = "Api.BaseUrl",
            Value = "https://api.example.com"
        }, CancellationToken.None));
        Assert.Equal(ExitCodes.Success, code1);
        Assert.Contains("https://api.example.com", out1);

        // Add unknown property to file
        var jsonObj = JsonNode.Parse(File.ReadAllText(_configPath))!.AsObject();
        jsonObj["CustomSection"] = new JsonObject { ["Flag"] = true };
        File.WriteAllText(_configPath, jsonObj.ToJsonString());

        var (code2, out2, _) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigSetCommandSettings
        {
            Key = "Output.Format",
            Value = "JSON"
        }, CancellationToken.None));
        Assert.Equal(ExitCodes.Success, code2);
        Assert.Contains("json", out2);

        var finalObj = JsonNode.Parse(File.ReadAllText(_configPath))!.AsObject();
        Assert.Equal("https://api.example.com", finalObj["Api"]!["BaseUrl"]!.GetValue<string>());
        Assert.Equal("json", finalObj["Output"]!["Format"]!.GetValue<string>());
        Assert.True(finalObj["CustomSection"]!["Flag"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData("Api.BaseUrl", "not-a-url")]
    [InlineData("Api.BaseUrl", "ftp://example.com")]
    [InlineData("Api.BaseUrl", "https://user:pass@example.com")]
    [InlineData("Output.Format", "xml")]
    [InlineData("Unknown.Key", "value")]
    public void SetCommand_InvalidInputs_Rejected(string key, string value)
    {
        var cmd = new ConfigSetCommand(_service);
        var (exitCode, _, stderr) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigSetCommandSettings
        {
            Key = key,
            Value = value
        }, CancellationToken.None));

        Assert.Equal(ExitCodes.InvalidArguments, exitCode);
        Assert.False(string.IsNullOrWhiteSpace(stderr));
        Assert.False(File.Exists(_configPath));
    }

    [Fact]
    public void SetCommand_WhenExistingFileInvalidJson_DoesNotOverwriteOriginalFile()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        const string corrupted = "{ invalid json";
        File.WriteAllText(_configPath, corrupted);

        var cmd = new ConfigSetCommand(_service);
        var (exitCode, _, stderr) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigSetCommandSettings
        {
            Key = "Output.Format",
            Value = "json"
        }, CancellationToken.None));

        Assert.Equal(ExitCodes.InvalidArguments, exitCode);
        Assert.Contains("invalid JSON", stderr);
        Assert.Equal(corrupted, File.ReadAllText(_configPath));
    }

    [Fact]
    public void SetCommand_WhenApiSectionIsNotObject_ReturnsErrorAndPreservesOriginalJson()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        const string original = """
            {
              "Api": "custom-value",
              "Output": {
                "Format": "table"
              }
            }
            """;
        File.WriteAllText(_configPath, original);

        var cmd = new ConfigSetCommand(_service);
        var (exitCode, _, stderr) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigSetCommandSettings
        {
            Key = "Api.BaseUrl",
            Value = "https://api.example.com"
        }, CancellationToken.None));

        Assert.Equal(ExitCodes.InvalidArguments, exitCode);
        Assert.Contains("Api", stderr);
        Assert.Contains("JSON object", stderr);
        Assert.Equal(original, File.ReadAllText(_configPath));
    }

    [Fact]
    public void SetCommand_WhenOutputSectionIsNotObject_ReturnsErrorAndPreservesOriginalJson()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        const string original = """
            {
              "Api": {
                "BaseUrl": "https://api.example.com"
              },
              "Output": ["json"]
            }
            """;
        File.WriteAllText(_configPath, original);

        var cmd = new ConfigSetCommand(_service);
        var (exitCode, _, stderr) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigSetCommandSettings
        {
            Key = "Output.Format",
            Value = "json"
        }, CancellationToken.None));

        Assert.Equal(ExitCodes.InvalidArguments, exitCode);
        Assert.Contains("Output", stderr);
        Assert.Contains("JSON object", stderr);
        Assert.Equal(original, File.ReadAllText(_configPath));
    }

    [Fact]
    public void SetCommand_WhenKnownPropertyIsNotString_ReturnsErrorAndPreservesOriginalJson()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);
        const string original = """
            {
              "Api": {
                "BaseUrl": 123
              },
              "Output": {
                "Format": "table"
              }
            }
            """;
        File.WriteAllText(_configPath, original);

        var cmd = new ConfigSetCommand(_service);
        var (exitCode, _, stderr) = RunCommand(() => cmd.Execute(CreateContext(), new ConfigSetCommandSettings
        {
            Key = "Api.BaseUrl",
            Value = "https://api.example.com"
        }, CancellationToken.None));

        Assert.Equal(ExitCodes.InvalidArguments, exitCode);
        Assert.Contains("BaseUrl", stderr);
        Assert.Contains("string", stderr);
        Assert.Equal(original, File.ReadAllText(_configPath));
    }

    [Fact]
    public void UnsetCommand_RemovesOnlyTargetKey_AndHandlesMissing()
    {
        var unsetCmd = new ConfigUnsetCommand(_service);

        // Missing file
        var (missingCode, missingOut, _) = RunCommand(() => unsetCmd.Execute(CreateContext(), new ConfigUnsetCommandSettings { Key = "Api.BaseUrl" }, CancellationToken.None));
        Assert.Equal(ExitCodes.Success, missingCode);
        Assert.Contains("не задана", missingOut);
        Assert.False(File.Exists(_configPath));

        // Unknown key
        var (unknownCode, _, _) = RunCommand(() => unsetCmd.Execute(CreateContext(), new ConfigUnsetCommandSettings { Key = "Bad.Key" }, CancellationToken.None));
        Assert.Equal(ExitCodes.InvalidArguments, unknownCode);

        // Set both, then unset one
        var setCmd = new ConfigSetCommand(_service);
        setCmd.Execute(CreateContext(), new ConfigSetCommandSettings { Key = "Api.BaseUrl", Value = "https://api.example.com" }, CancellationToken.None);
        setCmd.Execute(CreateContext(), new ConfigSetCommandSettings { Key = "Output.Format", Value = "json" }, CancellationToken.None);

        var (unsetCode, unsetOut, _) = RunCommand(() => unsetCmd.Execute(CreateContext(), new ConfigUnsetCommandSettings { Key = "Api.BaseUrl" }, CancellationToken.None));
        Assert.Equal(ExitCodes.Success, unsetCode);
        Assert.Contains("успешно удалена", unsetOut);

        var obj = JsonNode.Parse(File.ReadAllText(_configPath))!.AsObject();
        Assert.Null(obj["Api"]);
        Assert.Equal("json", obj["Output"]!["Format"]!.GetValue<string>());
    }

    [Fact]
    public void ConfigurationLoader_RespectsPrecedenceAndDefaultsAfterUnset()
    {
        var setCmd = new ConfigSetCommand(_service);
        setCmd.Execute(CreateContext(), new ConfigSetCommandSettings { Key = "Api.BaseUrl", Value = "https://file.example.com" }, CancellationToken.None);
        setCmd.Execute(CreateContext(), new ConfigSetCommandSettings { Key = "Output.Format", Value = "json" }, CancellationToken.None);

        // File used when no CLI override
        Assert.True(ConfigurationLoader.TryLoad(_configPath, null, null, out var fromFile, out _));
        Assert.Equal("https://file.example.com", fromFile.Api.BaseUrl);
        Assert.Equal("json", fromFile.Output.Format);

        // CLI overrides file
        Assert.True(ConfigurationLoader.TryLoad(_configPath, "https://cli.example.com", "table", out var fromCli, out _));
        Assert.Equal("https://cli.example.com", fromCli.Api.BaseUrl);
        Assert.Equal("table", fromCli.Output.Format);

        // Unset Output.Format -> falls back to default "table"
        var unsetCmd = new ConfigUnsetCommand(_service);
        unsetCmd.Execute(CreateContext(), new ConfigUnsetCommandSettings { Key = "Output.Format" }, CancellationToken.None);

        Assert.True(ConfigurationLoader.TryLoad(_configPath, null, null, out var afterUnset, out _));
        Assert.Equal("https://file.example.com", afterUnset.Api.BaseUrl);
        Assert.Equal("table", afterUnset.Output.Format);
    }

    private static (int ExitCode, string Stdout, string Stderr) RunCommand(Func<int> action)
    {
        var origOut = Console.Out;
        var origErr = Console.Error;
        using var swOut = new StringWriter();
        using var swErr = new StringWriter();
        Console.SetOut(swOut);
        Console.SetError(swErr);
        try
        {
            var code = action();
            return (code, swOut.ToString(), swErr.ToString());
        }
        finally
        {
            Console.SetOut(origOut);
            Console.SetError(origErr);
        }
    }

    private static CommandContext CreateContext() => new([], new FakeRemainingArguments(), "test", null);

    private sealed class FakeRemainingArguments : IRemainingArguments
    {
        public ILookup<string, string?> Parsed => Enumerable.Empty<string>().ToLookup(x => x, x => (string?)null);
        public IReadOnlyList<string> Raw => Array.Empty<string>();
    }
}
