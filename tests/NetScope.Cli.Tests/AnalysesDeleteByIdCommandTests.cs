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
public sealed class AnalysesDeleteByIdCommandTests : IDisposable
{
    private readonly HttpListener _listener;
    private readonly string _baseUrl;
    private readonly CancellationTokenSource _serverCts = new();
    private readonly Task _serverTask;

    private string? _lastMethod;
    private string? _lastPathAndQuery;
    private int _nextStatusCode = 204;
    private string _nextResponseBody = string.Empty;
    private int _requestCount;

    public AnalysesDeleteByIdCommandTests()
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
    public async Task DeleteById_WithYes_SendsDeleteAndReturnsSuccess()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 204;
        _nextResponseBody = string.Empty;

        var cmd = new AnalysesDeleteByIdCommand(factory);
        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesDeleteByIdCommandSettings
            {
                ApiUrl = _baseUrl,
                AnalysisId = 42,
                Confirm = true
            },
            CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("DELETE", _lastMethod);
        Assert.Equal("/api/analyses/42", _lastPathAndQuery);
    }

    [Fact]
    public async Task DeleteById_WithYesAndJson_OutputsDeletedJson()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 204;
        _nextResponseBody = string.Empty;

        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var cmd = new AnalysesDeleteByIdCommand(factory);
            var code = await cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesDeleteByIdCommandSettings
                {
                    ApiUrl = _baseUrl,
                    AnalysisId = 42,
                    Confirm = true,
                    OutputFormat = "json"
                },
                CancellationToken.None);

            Assert.Equal(ExitCodes.Success, code);
            Assert.Contains("\"status\":\"deleted\"", writer.ToString());
            Assert.Contains("\"analysisId\":42", writer.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public async Task DeleteById_WithoutYesInNonInteractive_ReturnsInvalidArgumentsWithoutHttp()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AnalysesDeleteByIdCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesDeleteByIdCommandSettings
            {
                ApiUrl = _baseUrl,
                AnalysisId = 42,
                Confirm = false
            },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Equal(0, _requestCount);
    }

    [Fact]
    public async Task DeleteById_Conflict409_MapsToConflictExitCode()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 409;
        _nextResponseBody = """{"status":409,"code":"ANALYSIS_IN_PROGRESS","detail":"Нельзя удалить активный анализ."}""";

        var cmd = new AnalysesDeleteByIdCommand(factory);
        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesDeleteByIdCommandSettings
            {
                ApiUrl = _baseUrl,
                AnalysisId = 42,
                Confirm = true
            },
            CancellationToken.None);

        Assert.Equal(ExitCodes.Conflict, code);
    }

    [Fact]
    public async Task DeleteById_NotFound404_MapsToNotFoundExitCode()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 404;
        _nextResponseBody = """{"status":404,"code":"ANALYSIS_NOT_FOUND","detail":"Анализ не найден."}""";

        var cmd = new AnalysesDeleteByIdCommand(factory);
        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesDeleteByIdCommandSettings
            {
                ApiUrl = _baseUrl,
                AnalysisId = 999,
                Confirm = true
            },
            CancellationToken.None);

        Assert.Equal(ExitCodes.NotFound, code);
    }

    private static CommandContext CreateContext() => new([], new FakeRemainingArguments(), "delete-by-id", null);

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
