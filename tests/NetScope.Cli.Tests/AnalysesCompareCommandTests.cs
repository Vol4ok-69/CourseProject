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
public sealed class AnalysesCompareCommandTests : IDisposable
{
    private readonly HttpListener _listener;
    private readonly string _baseUrl;
    private readonly CancellationTokenSource _serverCts = new();
    private readonly Task _serverTask;

    private string? _lastMethod;
    private string? _lastPathAndQuery;
    private int _nextStatusCode = 200;
    private string _nextResponseBody = string.Empty;
    private int _requestCount;

    public AnalysesCompareCommandTests()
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
                _lastMethod = ctx.Request.HttpMethod;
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
    public async Task Compare_InvalidArguments_ReturnsInvalidArgumentsWithoutHttpCall()
    {
        var command = new AnalysesCompareCommand(new CliApiClientFactory(new InMemoryTokenStore("jwt-1")));
        var ctx = new CommandContext([], new EmptyRemainingArguments(), "compare", null);

        Assert.Equal(ExitCodes.InvalidArguments, await command.ExecuteAsync(ctx, new AnalysesCompareCommandSettings { ProjectSelector = "1", ApiUrl = _baseUrl }, CancellationToken.None));
        Assert.Equal(ExitCodes.InvalidArguments, await command.ExecuteAsync(ctx, new AnalysesCompareCommandSettings { ProjectSelector = "1", BaseAnalysisId = 10, ApiUrl = _baseUrl }, CancellationToken.None));
        Assert.Equal(ExitCodes.InvalidArguments, await command.ExecuteAsync(ctx, new AnalysesCompareCommandSettings { ProjectSelector = "1", BaseAnalysisId = 10, TargetAnalysisId = 10, ApiUrl = _baseUrl }, CancellationToken.None));
        Assert.Equal(ExitCodes.InvalidArguments, await command.ExecuteAsync(ctx, new AnalysesCompareCommandSettings { ProjectSelector = "1", TargetAnalysisId = 10, BaseCommit = "abc", ApiUrl = _baseUrl }, CancellationToken.None));
        Assert.Equal(ExitCodes.InvalidArguments, await command.ExecuteAsync(ctx, new AnalysesCompareCommandSettings { ProjectSelector = "1", BaseCommit = "abc", ApiUrl = _baseUrl }, CancellationToken.None));
        Assert.Equal(0, _requestCount);
    }

    [Fact]
    public async Task Compare_AllThreeModes_BuildExpectedRequestsAndFormatTableAndJson()
    {
        _nextStatusCode = 200;
        _nextResponseBody = """
            {
              "baseAnalysis": { "id": 10, "commitId": 1, "commitHash": "aaaa1111bbbb2222", "commitDate": "2026-12-01T10:00:00Z", "completedAt": "2026-12-01T10:01:00Z", "findingsCount": 1 },
              "targetAnalysis": { "id": 12, "commitId": 2, "commitHash": "cccc3333dddd4444", "commitDate": "2026-12-02T10:00:00Z", "completedAt": "2026-12-02T10:01:00Z", "findingsCount": 2 },
              "summary": {
                "baseTotalCount": 1, "targetTotalCount": 2, "addedCount": 1, "resolvedCount": 0, "unchangedCount": 1, "netDelta": 1,
                "addedBySeverity": { "critical": 0, "error": 1, "warning": 0, "info": 0 },
                "resolvedBySeverity": { "critical": 0, "error": 0, "warning": 0, "info": 0 },
                "unchangedBySeverity": { "critical": 0, "error": 0, "warning": 1, "info": 0 }
              },
              "added": [{ "id": 20, "filePath": "src/New.cs", "lineNumber": 5, "rule": "SEC001", "message": "Secret", "severity": "Error", "analyzerType": "Security" }],
              "resolved": [],
              "unchanged": [{ "id": 19, "filePath": "src/Keep.cs", "lineNumber": 10, "rule": "CSHARP001", "message": "Large", "severity": "Warning", "analyzerType": "CSharp" }]
            }
            """;

        var command = new AnalysesCompareCommand(new CliApiClientFactory(new InMemoryTokenStore("jwt-1")));
        var ctx = new CommandContext([], new EmptyRemainingArguments(), "compare", null);

        var prevOut = Console.Out;
        var prevAnsi = Spectre.Console.AnsiConsole.Console;
        try
        {
            using (var sw = new StringWriter())
            {
                Console.SetOut(sw);
                Spectre.Console.AnsiConsole.Console = Spectre.Console.AnsiConsole.Create(new Spectre.Console.AnsiConsoleSettings
                {
                    Out = new Spectre.Console.AnsiConsoleOutput(sw),
                    ColorSystem = Spectre.Console.ColorSystemSupport.NoColors
                });
                var code = await command.ExecuteAsync(ctx, new AnalysesCompareCommandSettings
                {
                    ProjectSelector = "5",
                    BaseAnalysisId = 10,
                    TargetAnalysisId = 12,
                    ShowUnchanged = true,
                    ApiUrl = _baseUrl,
                    OutputFormat = "table"
                }, CancellationToken.None);
                Assert.Equal(ExitCodes.Success, code);
                Assert.Equal("GET", _lastMethod);
                Assert.Equal("/api/projects/5/analyses/compare?baseAnalysisId=10&targetAnalysisId=12", _lastPathAndQuery);
                var text = sw.ToString();
                Assert.Contains("Дельта: +1", text);
                Assert.Contains("SEC001", text);
                Assert.Contains("CSHARP001", text);
            }

            using (var sw = new StringWriter())
            {
                Console.SetOut(sw);
                var code = await command.ExecuteAsync(ctx, new AnalysesCompareCommandSettings
                {
                    ProjectSelector = "5",
                    TargetAnalysisId = 12,
                    ApiUrl = _baseUrl,
                    OutputFormat = "json"
                }, CancellationToken.None);
                Assert.Equal(ExitCodes.Success, code);
                Assert.Equal("/api/projects/5/analyses/compare?targetAnalysisId=12", _lastPathAndQuery);
                using var doc = JsonDocument.Parse(sw.ToString());
                Assert.Equal(1, doc.RootElement.GetProperty("summary").GetProperty("netDelta").GetInt32());
            }

            using (var sw = new StringWriter())
            {
                Console.SetOut(sw);
                var code = await command.ExecuteAsync(ctx, new AnalysesCompareCommandSettings
                {
                    ProjectSelector = "5",
                    BaseCommit = "aaaa1111",
                    TargetCommit = "cccc3333",
                    ApiUrl = _baseUrl,
                    OutputFormat = "json"
                }, CancellationToken.None);
                Assert.Equal(ExitCodes.Success, code);
                Assert.Equal("/api/projects/5/analyses/compare?baseCommit=aaaa1111&targetCommit=cccc3333", _lastPathAndQuery);
            }
        }
        finally
        {
            Spectre.Console.AnsiConsole.Console = prevAnsi;
            Console.SetOut(prevOut);
        }
    }

    [Theory]
    [InlineData(404, "ANALYSIS_NOT_FOUND", ExitCodes.NotFound)]
    [InlineData(409, "ANALYSIS_NOT_COMPLETED", ExitCodes.Conflict)]
    public async Task Compare_ApiErrors_MapToExpectedExitCodes(int status, string code, int expectedExitCode)
    {
        _nextStatusCode = status;
        _nextResponseBody = $$"""{ "title": "Ошибка", "detail": "Описание ошибки", "status": {{status}}, "code": "{{code}}" }""";

        var command = new AnalysesCompareCommand(new CliApiClientFactory(new InMemoryTokenStore("jwt-1")));
        var ctx = new CommandContext([], new EmptyRemainingArguments(), "compare", null);

        var exitCode = await command.ExecuteAsync(ctx, new AnalysesCompareCommandSettings
        {
            ProjectSelector = "5",
            TargetAnalysisId = 12,
            ApiUrl = _baseUrl,
            OutputFormat = "table"
        }, CancellationToken.None);

        Assert.Equal(expectedExitCode, exitCode);
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed class InMemoryTokenStore(string token) : ITokenStore
    {
        public Task<string?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult<string?>(token);
        public Task SetAsync(string newToken, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DeleteAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class EmptyRemainingArguments : IRemainingArguments
    {
        public IReadOnlyList<string> Raw => [];
        public ILookup<string, string?> Parsed => Enumerable.Empty<string>().ToLookup(x => x, x => (string?)x);
    }
}
