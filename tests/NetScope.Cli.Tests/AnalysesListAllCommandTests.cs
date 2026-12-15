using System.Net;
using System.Net.Sockets;
using System.Text;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Commands.Analyses;
using NetScope.Cli.Common;
using NetScope.Cli.Security;
using Spectre.Console.Cli;
using Xunit;

namespace NetScope.Cli.Tests;

[Collection("ConsoleTests")]
public sealed class AnalysesListAllCommandTests : IDisposable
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

    public AnalysesListAllCommandTests()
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
    public async Task ListAll_WithFiltersAndPagination_BuildsExpectedQueryAndTableOutput()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = """
            {
              "items": [
                {
                  "id": 42,
                  "projectId": 5,
                  "projectName": "NetScope",
                  "commitId": 9,
                  "commitHash": "1234567890abcdef",
                  "status": "Completed",
                  "criticalCount": 1,
                  "errorCount": 2,
                  "warningCount": 3,
                  "infoCount": 4,
                  "createdAt": "2026-12-15T12:00:00Z"
                }
              ],
              "page": 2,
              "pageSize": 10,
              "totalCount": 25
            }
            """;

        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var cmd = new AnalysesListAllCommand(factory);
            var code = await cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesListAllCommandSettings
                {
                    ApiUrl = _baseUrl,
                    ProjectId = 5,
                    Status = "completed",
                    All = true,
                    Page = 2,
                    PageSize = 10,
                    OutputFormat = "table"
                },
                CancellationToken.None);

            Assert.Equal(ExitCodes.Success, code);
            Assert.Equal("GET", _lastMethod);
            Assert.Equal("/api/analyses?page=2&pageSize=10&projectId=5&status=Completed&all=true", _lastPathAndQuery);
            Assert.Contains("Страница 2 из 3, всего 25", writer.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public async Task ListAll_JsonFormat_OutputsPagedResult()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = """{"items":[],"page":1,"pageSize":20,"totalCount":0}""";

        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var cmd = new AnalysesListAllCommand(factory);
            var code = await cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesListAllCommandSettings
                {
                    ApiUrl = _baseUrl,
                    OutputFormat = "json"
                },
                CancellationToken.None);

            Assert.Equal(ExitCodes.Success, code);
            Assert.Equal("/api/analyses?page=1&pageSize=20", _lastPathAndQuery);
            Assert.Contains("\"totalCount\":0", writer.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Theory]
    [InlineData(0, null, 1, 20)]
    [InlineData(-1, null, 1, 20)]
    [InlineData(null, "UnknownStatus", 1, 20)]
    [InlineData(null, "99", 1, 20)]
    [InlineData(null, null, 0, 20)]
    [InlineData(null, null, 1, 0)]
    [InlineData(null, null, 1, 101)]
    public async Task ListAll_InvalidArguments_ReturnsInvalidArgumentsWithoutHttp(
        int? projectId,
        string? status,
        int page,
        int pageSize)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AnalysesListAllCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesListAllCommandSettings
            {
                ApiUrl = _baseUrl,
                ProjectId = projectId,
                Status = status,
                Page = page,
                PageSize = pageSize
            },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Equal(0, _requestCount);
    }

    private static CommandContext CreateContext() => new([], new FakeRemainingArguments(), "list-all", null);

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
