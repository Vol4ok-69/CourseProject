using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Commands.Analyses;
using NetScope.Cli.Common;
using NetScope.Cli.Security;
using Spectre.Console.Cli;
using Xunit;

namespace NetScope.Cli.Tests;

[Collection("ConsoleTests")]
public sealed class AnalysesExportCommandTests : IDisposable
{
    private readonly HttpListener _listener;
    private readonly string _baseUrl;
    private readonly CancellationTokenSource _serverCts = new();
    private readonly Task _serverTask;

    private string? _lastPathAndQuery;
    private int _nextStatusCode = 200;
    private string _nextResponseBody = SampleAnalysisJson;
    private int _requestCount;

    private const string SampleAnalysisJson = """
        {
          "id": 42,
          "commitId": 9,
          "status": "Completed",
          "createdAt": "2026-12-15T10:00:00Z",
          "completedAt": "2026-12-15T10:01:00Z",
          "results": [
            {
              "id": 101,
              "rule": "SEC001",
              "diagnosticCode": null,
              "analyzerType": "Security",
              "severity": "Critical",
              "filePath": "src\\Api\\Program.cs",
              "lineNumber": 12,
              "columnNumber": 5,
              "message": "Обнаружен секрет.",
              "recommendation": "Вынесите в переменные окружения."
            },
            {
              "id": 102,
              "rule": "CSHARP001",
              "diagnosticCode": "CS0001",
              "analyzerType": "CSharp",
              "severity": "Warning",
              "filePath": "tests/SampleTests.cs",
              "lineNumber": 30,
              "columnNumber": 1,
              "message": "Большой класс.",
              "recommendation": null
            },
            {
              "id": 103,
              "rule": "DB01",
              "diagnosticCode": null,
              "analyzerType": "Database",
              "severity": "Error",
              "filePath": "",
              "lineNumber": 0,
              "columnNumber": null,
              "message": "Отсутствует первичный ключ.",
              "recommendation": "Добавьте PK."
            }
          ]
        }
        """;

    public AnalysesExportCommandTests()
    {
        var port = GetFreePort();
        _baseUrl = $"http://127.0.0.1:{port}/";
        _listener = new HttpListener();
        _listener.Prefixes.Add(_baseUrl);
        _listener.Start();

        _serverTask = Task.Run(async () =>
        {
            while (!_serverCts.Token.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try { ctx = await _listener.GetContextAsync(); }
                catch { break; }

                _requestCount++;
                _lastPathAndQuery = ctx.Request.Url?.PathAndQuery;

                ctx.Response.StatusCode = _nextStatusCode;
                ctx.Response.ContentType = "application/json";
                var bytes = Encoding.UTF8.GetBytes(_nextResponseBody);
                ctx.Response.ContentLength64 = bytes.Length;
                await ctx.Response.OutputStream.WriteAsync(bytes);
                ctx.Response.Close();
            }
        });
    }

    public void Dispose()
    {
        _serverCts.Cancel();
        _listener.Stop();
        _listener.Close();
        try { _serverTask.Wait(TimeSpan.FromSeconds(2)); } catch { }
        _serverCts.Dispose();
    }

    [Fact]
    public async Task Export_FlatWithMeta_OutputsDesktopCompatibleJson()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = SampleAnalysisJson;

        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var cmd = new AnalysesExportCommand(factory);
            var code = await cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesExportCommandSettings
                {
                    ApiUrl = _baseUrl,
                    AnalysisId = 42
                },
                CancellationToken.None);

            Assert.Equal(ExitCodes.Success, code);
            Assert.Equal("/api/analyses/42", _lastPathAndQuery);

            using var doc = JsonDocument.Parse(writer.ToString());
            var root = doc.RootElement;
            Assert.True(root.TryGetProperty("meta", out var meta));
            Assert.Equal(42, meta.GetProperty("analysisId").GetInt32());
            Assert.Equal(3, meta.GetProperty("totalFindings").GetInt32());
            Assert.Equal(3, meta.GetProperty("exportedFindings").GetInt32());
            Assert.Equal(1, meta.GetProperty("summary").GetProperty("Critical").GetInt32());
            Assert.True(root.TryGetProperty("findings", out var findings));
            Assert.Equal(3, findings.GetArrayLength());
            Assert.Equal(5, findings[0].GetProperty("columnNumber").GetInt32());
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public async Task Export_ByFileWithExcludeAndNoMeta_GroupsAndNormalizesPaths()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = SampleAnalysisJson;

        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var cmd = new AnalysesExportCommand(factory);
            var code = await cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesExportCommandSettings
                {
                    ApiUrl = _baseUrl,
                    AnalysisId = 42,
                    Group = "by-file",
                    Exclude = ["tests/"],
                    NoMeta = true,
                    Compact = true
                },
                CancellationToken.None);

            Assert.Equal(ExitCodes.Success, code);
            var raw = writer.ToString().Trim();
            Assert.DoesNotContain("\n", raw);

            using var doc = JsonDocument.Parse(raw);
            var root = doc.RootElement;
            Assert.False(root.TryGetProperty("meta", out _));
            Assert.True(root.TryGetProperty("files", out var files));
            Assert.True(files.TryGetProperty("(без файла)", out _));
            Assert.True(files.TryGetProperty("src\\Api\\Program.cs", out _));
            Assert.False(files.TryGetProperty("tests/SampleTests.cs", out _));
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public async Task Export_ByRuleWithSeverityAnalyzerAndRuleFilters_FiltersCorrectly()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = SampleAnalysisJson;

        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var cmd = new AnalysesExportCommand(factory);
            var code = await cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesExportCommandSettings
                {
                    ApiUrl = _baseUrl,
                    AnalysisId = 42,
                    Group = "by-rule",
                    Severity = ["Critical,Error"],
                    Analyzer = ["Security"],
                    Rule = ["SEC001"]
                },
                CancellationToken.None);

            Assert.Equal(ExitCodes.Success, code);
            using var doc = JsonDocument.Parse(writer.ToString());
            var rules = doc.RootElement.GetProperty("rules");
            Assert.True(rules.TryGetProperty("SEC001", out var secItems));
            Assert.Single(secItems.EnumerateArray());
            Assert.False(rules.TryGetProperty("DB01", out _));
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public async Task Export_WithOutFile_WritesUtf8WithoutBom()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = SampleAnalysisJson;

        var tempDir = Path.Combine(Path.GetTempPath(), "netscope-cli-export-" + Guid.NewGuid().ToString("N"));
        var outPath = Path.Combine(tempDir, "nested", "findings.json");

        try
        {
            var cmd = new AnalysesExportCommand(factory);
            var code = await cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesExportCommandSettings
                {
                    ApiUrl = _baseUrl,
                    AnalysisId = 42,
                    OutputPath = outPath
                },
                CancellationToken.None);

            Assert.Equal(ExitCodes.Success, code);
            Assert.True(File.Exists(outPath));

            var bytes = await File.ReadAllBytesAsync(outPath);
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);

            var content = Encoding.UTF8.GetString(bytes);
            Assert.Contains("Обнаружен секрет.", content);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData(0, "flat", null, null)]
    [InlineData(42, "invalid", null, null)]
    [InlineData(42, "flat", "Fatal", null)]
    [InlineData(42, "flat", null, "Python")]
    public async Task Export_InvalidArguments_ReturnsInvalidArgumentsWithoutHttp(
        int analysisId,
        string group,
        string? severity,
        string? analyzer)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AnalysesExportCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesExportCommandSettings
            {
                ApiUrl = _baseUrl,
                AnalysisId = analysisId,
                Group = group,
                Severity = severity is null ? null : [severity],
                Analyzer = analyzer is null ? null : [analyzer]
            },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Equal(0, _requestCount);
    }

    [Fact]
    public async Task Export_WithOutAndJsonOutputFormat_OutputsStructuredJsonMetadata()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = SampleAnalysisJson;

        var tempDir = Path.Combine(Path.GetTempPath(), "netscope-cli-export-json-" + Guid.NewGuid().ToString("N"));
        var outPath = Path.Combine(tempDir, "findings.json");
        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var cmd = new AnalysesExportCommand(factory);
            var code = await cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesExportCommandSettings
                {
                    ApiUrl = _baseUrl,
                    AnalysisId = 42,
                    OutputPath = outPath,
                    OutputFormat = "json"
                },
                CancellationToken.None);

            Assert.Equal(ExitCodes.Success, code);
            Assert.True(File.Exists(outPath));

            using var doc = JsonDocument.Parse(writer.ToString());
            Assert.Equal("exported", doc.RootElement.GetProperty("status").GetString());
            Assert.Equal(42, doc.RootElement.GetProperty("analysisId").GetInt32());
            Assert.Equal(Path.GetFullPath(outPath), doc.RootElement.GetProperty("path").GetString());
        }
        finally
        {
            Console.SetOut(originalOut);
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Export_LowercaseRuleFilter_NormalizesSelectedRulesToUpperCase()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = SampleAnalysisJson;

        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var cmd = new AnalysesExportCommand(factory);
            var code = await cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesExportCommandSettings
                {
                    ApiUrl = _baseUrl,
                    AnalysisId = 42,
                    Rule = ["sec001"]
                },
                CancellationToken.None);

            Assert.Equal(ExitCodes.Success, code);
            using var doc = JsonDocument.Parse(writer.ToString());
            var selectedRules = doc.RootElement.GetProperty("meta").GetProperty("selectedRules")
                .EnumerateArray()
                .Select(e => e.GetString())
                .ToList();
            Assert.Equal(["SEC001"], selectedRules);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Theory]
    [InlineData("   ", null, null, null, null)]
    [InlineData(null, "", null, null, null)]
    [InlineData(null, null, ",", null, null)]
    [InlineData(null, null, null, "  ", null)]
    [InlineData(null, null, null, null, " , ")]
    public async Task Export_ExplicitEmptyOptions_ReturnsInvalidArgumentsWithoutHttp(
        string? outputPath,
        string? severity,
        string? analyzer,
        string? rule,
        string? exclude)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AnalysesExportCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesExportCommandSettings
            {
                ApiUrl = _baseUrl,
                AnalysisId = 42,
                OutputPath = outputPath,
                Severity = severity is null ? null : [severity],
                Analyzer = analyzer is null ? null : [analyzer],
                Rule = rule is null ? null : [rule],
                Exclude = exclude is null ? null : [exclude]
            },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Equal(0, _requestCount);
    }

    private static CommandContext CreateContext() => new([], new FakeRemainingArguments(), "export", null);

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private sealed class InMemoryTokenStore(string? initial = null) : ITokenStore
    {
        private string? _token = initial;
        public Task<string?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(_token);
        public Task SetAsync(string token, CancellationToken cancellationToken = default) { _token = token; return Task.CompletedTask; }
        public Task DeleteAsync(CancellationToken cancellationToken = default) { _token = null; return Task.CompletedTask; }
    }

    private sealed class FakeRemainingArguments : IRemainingArguments
    {
        public ILookup<string, string?> Parsed => Enumerable.Empty<string>().ToLookup(x => x, x => (string?)null);
        public IReadOnlyList<string> Raw => Array.Empty<string>();
    }
}
