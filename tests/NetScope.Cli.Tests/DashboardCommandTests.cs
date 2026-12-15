using System.Net;
using System.Net.Sockets;
using System.Text;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Commands.Dashboard;
using NetScope.Cli.Common;
using NetScope.Cli.Security;
using Spectre.Console.Cli;
using Xunit;

namespace NetScope.Cli.Tests;

[Collection("ConsoleTests")]
public sealed class DashboardCommandTests : IDisposable
{
    private readonly HttpListener _listener;
    private readonly string _baseUrl;
    private readonly CancellationTokenSource _serverCts = new();
    private readonly Task _serverTask;

    private string? _lastMethod;
    private string? _lastPathAndQuery;
    private int _nextStatusCode = 200;
    private string _nextResponseBody = string.Empty;

    public DashboardCommandTests()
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

                _lastMethod = ctx.Request.HttpMethod;
                _lastPathAndQuery = ctx.Request.Url?.PathAndQuery;

                ctx.Response.StatusCode = _nextStatusCode;
                ctx.Response.ContentType = _nextStatusCode >= 400 ? "application/problem+json" : "application/json";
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
    public async Task DashboardCommand_TableAndAllFlag_CallsExpectedEndpointAndOutputsSummary()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = """
            {
              "summary": {
                "projectsCount": 3,
                "analysesCount": 12,
                "activeAnalysesCount": 1,
                "totalFindingsCount": 9,
                "criticalCount": 2,
                "errorCount": 3,
                "warningCount": 4,
                "infoCount": 0
              },
              "recentProjects": [
                {
                  "id": 10,
                  "name": "NetScope",
                  "analysesCount": 5,
                  "latestAnalysisStatus": "Completed",
                  "latestFindingsCount": 4,
                  "latestCriticalCount": 1
                }
              ],
              "recentAnalyses": [
                {
                  "id": 42,
                  "projectId": 10,
                  "projectName": "NetScope",
                  "commitHash": "abcdef1234567",
                  "status": "Completed",
                  "criticalCount": 1,
                  "errorCount": 1,
                  "warningCount": 2,
                  "infoCount": 0,
                  "createdAt": "2026-12-15T10:00:00Z"
                }
              ]
            }
            """;

        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var cmd = new DashboardCommand(factory);
            var code = await cmd.ExecuteAsync(
                CreateContext(),
                new DashboardCommandSettings
                {
                    ApiUrl = _baseUrl,
                    All = true,
                    OutputFormat = "table"
                },
                CancellationToken.None);

            Assert.Equal(ExitCodes.Success, code);
            Assert.Equal("GET", _lastMethod);
            Assert.Equal("/api/dashboard/overview?all=true", _lastPathAndQuery);
            var output = writer.ToString();
            Assert.Contains("Проекты: 3", output);
            Assert.Contains("Анализы: 12 (активных: 1)", output);
            Assert.Contains("Critical: 2", output);
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public async Task DashboardCommand_JsonFormat_OutputsValidJson()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = """
            {
              "summary": {
                "projectsCount": 1,
                "analysesCount": 2,
                "activeAnalysesCount": 0,
                "totalFindingsCount": 0,
                "criticalCount": 0,
                "errorCount": 0,
                "warningCount": 0,
                "infoCount": 0
              },
              "recentProjects": [],
              "recentAnalyses": []
            }
            """;

        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var cmd = new DashboardCommand(factory);
            var code = await cmd.ExecuteAsync(
                CreateContext(),
                new DashboardCommandSettings
                {
                    ApiUrl = _baseUrl,
                    OutputFormat = "json"
                },
                CancellationToken.None);

            Assert.Equal(ExitCodes.Success, code);
            Assert.Equal("/api/dashboard/overview", _lastPathAndQuery);
            Assert.Contains("\"projectsCount\":1", writer.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public async Task DashboardCommand_Unauthorized_ReturnsAuthenticationFailed()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 401;
        _nextResponseBody = """{"status":401,"title":"Unauthorized","detail":"Требуется авторизация."}""";

        var cmd = new DashboardCommand(factory);
        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new DashboardCommandSettings { ApiUrl = _baseUrl },
            CancellationToken.None);

        Assert.Equal(ExitCodes.AuthenticationFailed, code);
    }

    [Fact]
    public async Task DashboardCommand_NetworkError_ReturnsApiError()
    {
        var closedPort = GetFreePort();
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new DashboardCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new DashboardCommandSettings { ApiUrl = $"http://127.0.0.1:{closedPort}/" },
            CancellationToken.None);

        Assert.Equal(ExitCodes.ApiError, code);
    }

    private static CommandContext CreateContext() => new([], new FakeRemainingArguments(), "dashboard", null);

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
