using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Commands.GitHub;
using NetScope.Cli.Common;
using NetScope.Cli.Security;
using Spectre.Console;
using Spectre.Console.Cli;
using Spectre.Console.Rendering;
using Xunit;

namespace NetScope.Cli.Tests;

[CollectionDefinition("ConsoleTests", DisableParallelization = true)]
public sealed class ConsoleTestsCollection
{
}

[Collection("ConsoleTests")]
public sealed class GitHubCommandsTests : IDisposable
{
    private readonly HttpListener _listener;
    private readonly string _baseUrl;
    private readonly CancellationTokenSource _serverCts = new();
    private readonly Task _serverTask;

    private string? _lastMethod;
    private string? _lastPath;
    private string? _lastBody;
    private string? _lastAuth;
    private int _nextStatusCode = 200;
    private string _nextResponseBody = "{}";
    private string? _nextRetryAfter;
    private int _requestCount;

    public GitHubCommandsTests()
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
                _lastPath = ctx.Request.Url?.AbsolutePath;
                _lastAuth = ctx.Request.Headers["Authorization"];
                using (var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                {
                    _lastBody = await sr.ReadToEndAsync(_serverCts.Token);
                }

                ctx.Response.StatusCode = _nextStatusCode;
                ctx.Response.ContentType = "application/json";
                if (_nextRetryAfter is not null)
                {
                    ctx.Response.Headers["Retry-After"] = _nextRetryAfter;
                }

                var bytes = Encoding.UTF8.GetBytes(_nextResponseBody);
                await ctx.Response.OutputStream.WriteAsync(bytes, _serverCts.Token);
                ctx.Response.Close();
            }
        });
    }

    public void Dispose()
    {
        _serverCts.Cancel();
        _listener.Stop();
    }

    [Theory]
    [InlineData("table")]
    [InlineData("json")]
    public async Task StatusCommand_Connected_ReturnsSuccess(string format)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = "{\"isConnected\":true,\"gitHubUsername\":\"octocat\",\"connectedAt\":\"2026-12-01T10:00:00Z\"}";

        var cmd = new GitHubStatusCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new GitHubCommandSettings { ApiUrl = _baseUrl, OutputFormat = format }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("GET", _lastMethod);
        Assert.Equal("/api/auth/me/github", _lastPath);
        Assert.Equal("Bearer jwt-1", _lastAuth);
    }

    [Fact]
    public async Task StatusCommand_NotConnected_ReturnsSuccess()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = "{\"isConnected\":false,\"gitHubUsername\":null,\"connectedAt\":null}";

        var cmd = new GitHubStatusCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new GitHubCommandSettings { ApiUrl = _baseUrl }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
    }

    [Theory]
    [InlineData(401, ExitCodes.AuthenticationFailed)]
    [InlineData(404, ExitCodes.NotFound)]
    public async Task StatusCommand_HttpErrors_MapToExpectedExitCodes(int status, int expectedExitCode)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = status;
        _nextResponseBody = "{}";

        var cmd = new GitHubStatusCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new GitHubCommandSettings { ApiUrl = _baseUrl }, CancellationToken.None);

        Assert.Equal(expectedExitCode, code);
    }

    [Fact]
    public async Task StatusCommand_Cancelled_ReturnsInterrupted()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var cmd = new GitHubStatusCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new GitHubCommandSettings { ApiUrl = _baseUrl }, cts.Token);

        Assert.Equal(ExitCodes.Interrupted, code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ConnectCommand_EmptyOrWhitespacePat_RejectedWithoutHttp(string pat)
    {
        var before = _requestCount;
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var console = new FakeSecretConsole(pat);

        var cmd = new GitHubConnectCommand(factory, console);
        var code = await cmd.ExecuteAsync(CreateContext(), new GitHubCommandSettings { ApiUrl = _baseUrl }, CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Equal(before, _requestCount);
    }

    [Fact]
    public async Task ConnectCommand_ValidPat_SendsPutAndNeverLeaksPat()
    {
        const string testPat = "github_pat_test_secret_98765";
        var store = new InMemoryTokenStore("jwt-1");
        var factory = new CliApiClientFactory(store);
        var console = new FakeSecretConsole(testPat);
        _nextStatusCode = 200;
        _nextResponseBody = "{\"isConnected\":true,\"gitHubUsername\":\"octocat\",\"connectedAt\":\"2026-12-01T10:00:00Z\"}";

        var cmd = new GitHubConnectCommand(factory, console);
        var code = await cmd.ExecuteAsync(CreateContext(), new GitHubCommandSettings { ApiUrl = _baseUrl, OutputFormat = "json" }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("PUT", _lastMethod);
        Assert.Equal("/api/auth/me/github", _lastPath);
        Assert.Contains($"\"token\":\"{testPat}\"", _lastBody);
        Assert.DoesNotContain(testPat, console.Output);
        Assert.Equal("jwt-1", store.Token);
    }

    [Theory]
    [InlineData(400, ExitCodes.ApiError)]
    [InlineData(401, ExitCodes.AuthenticationFailed)]
    [InlineData(502, ExitCodes.ApiError)]
    [InlineData(429, ExitCodes.ApiError)]
    public async Task ConnectCommand_HttpErrors_MapCorrectly(int status, int expectedExitCode)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = status;
        _nextRetryAfter = status == 429 ? "30" : null;
        _nextResponseBody = "{}";

        var cmd = new GitHubConnectCommand(factory, new FakeSecretConsole("pat-1"));
        var code = await cmd.ExecuteAsync(CreateContext(), new GitHubCommandSettings { ApiUrl = _baseUrl }, CancellationToken.None);

        Assert.Equal(expectedExitCode, code);
        _nextRetryAfter = null;
    }

    [Fact]
    public async Task ConnectCommand_JsonMode_RoutesGuideAndPromptToConsoleAndOnlyJsonToStdout()
    {
        const string testPat = "ghp_AUTH04_SECRET_TEST_VALUE_123456";
        var store = new InMemoryTokenStore("jwt-1");
        var factory = new CliApiClientFactory(store);
        var guideAndPromptConsole = new FakeSecretConsole(testPat);
        _nextStatusCode = 200;
        _nextResponseBody = "{\"isConnected\":true,\"gitHubUsername\":\"octocat\",\"connectedAt\":\"2026-12-01T10:00:00Z\"}";

        var origOut = Console.Out;
        var origErr = Console.Error;
        using var swOut = new StringWriter();
        using var swErr = new StringWriter();
        Console.SetOut(swOut);
        Console.SetError(swErr);
        try
        {
            var cmd = new GitHubConnectCommand(factory, guideAndPromptConsole);
            var code = await cmd.ExecuteAsync(CreateContext(), new GitHubCommandSettings { ApiUrl = _baseUrl, OutputFormat = "json" }, CancellationToken.None);

            Assert.Equal(ExitCodes.Success, code);

            var stdout = swOut.ToString();
            var stderr = swErr.ToString();
            var consoleOut = guideAndPromptConsole.Output;

            using var doc = JsonDocument.Parse(stdout);
            Assert.True(doc.RootElement.GetProperty("isConnected").GetBoolean());
            Assert.Equal("octocat", doc.RootElement.GetProperty("gitHubUsername").GetString());

            Assert.DoesNotContain("Fine-grained Personal Access Token", stdout);
            Assert.DoesNotContain("GitHub Personal Access Token (PAT):", stdout);
            Assert.DoesNotContain(testPat, stdout);
            Assert.DoesNotContain(testPat, stderr);
            Assert.DoesNotContain(testPat, consoleOut);

            Assert.Contains("Fine-grained Personal Access Token", consoleOut);
            Assert.Contains("GitHub Personal Access Token (PAT):", consoleOut);

            Assert.Equal("PUT", _lastMethod);
            Assert.Equal("/api/auth/me/github", _lastPath);
            Assert.Contains($"\"token\":\"{testPat}\"", _lastBody);
            Assert.Equal("jwt-1", store.Token);
        }
        finally
        {
            Console.SetOut(origOut);
            Console.SetError(origErr);
        }
    }

    [Fact]
    public async Task ConnectCommand_JsonMode_ProductionConsole_RoutesGuideAndPromptToStderr()
    {
        var store = new InMemoryTokenStore("jwt-1");
        var factory = new CliApiClientFactory(store);

        var before = _requestCount;
        var origIn = Console.In;
        var origOut = Console.Out;
        var origErr = Console.Error;
        using var emptyInput = new StringReader(string.Empty);
        using var swOut = new StringWriter();
        using var swErr = new StringWriter();

        // The production console branch must be exercised, but the test must never
        // wait for a person to enter a PAT. Supply EOF and restore all global streams.
        Console.SetIn(emptyInput);
        Console.SetOut(swOut);
        Console.SetError(swErr);
        try
        {
            var cmd = new GitHubConnectCommand(factory);
            var code = await cmd.ExecuteAsync(
                CreateContext(),
                new GitHubCommandSettings { ApiUrl = _baseUrl, OutputFormat = "json" },
                CancellationToken.None);

            var stdout = swOut.ToString();
            var stderr = swErr.ToString();

            Assert.NotEqual(ExitCodes.Success, code);
            Assert.Equal(before, _requestCount);
            Assert.Null(_lastMethod);
            Assert.DoesNotContain("Fine-grained Personal Access Token", stdout);
            Assert.DoesNotContain("GitHub Personal Access Token (PAT):", stdout);
            Assert.Contains("Fine-grained Personal Access Token", stderr);
            Assert.Contains("GitHub Personal Access Token (PAT):", stderr);
        }
        finally
        {
            Console.SetIn(origIn);
            Console.SetOut(origOut);
            Console.SetError(origErr);
        }
    }

    [Fact]
    public async Task DisconnectCommand_WithYes_SendsDelete()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = "{\"isConnected\":false,\"gitHubUsername\":null,\"connectedAt\":null}";

        var cmd = new GitHubDisconnectCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new GitHubDisconnectCommandSettings { ApiUrl = _baseUrl, Confirm = true }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("DELETE", _lastMethod);
        Assert.Equal("/api/auth/me/github", _lastPath);
    }

    [Fact]
    public async Task DisconnectCommand_WithoutYesInNonInteractive_DoesNotSendDelete()
    {
        var before = _requestCount;
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));

        var cmd = new GitHubDisconnectCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new GitHubDisconnectCommandSettings { ApiUrl = _baseUrl, Confirm = false }, CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Equal(before, _requestCount);
    }

    [Theory]
    [InlineData(401, ExitCodes.AuthenticationFailed)]
    [InlineData(404, ExitCodes.NotFound)]
    public async Task DisconnectCommand_HttpErrors_MapCorrectly(int status, int expectedExitCode)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = status;
        _nextResponseBody = "{}";

        var cmd = new GitHubDisconnectCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new GitHubDisconnectCommandSettings { ApiUrl = _baseUrl, Confirm = true }, CancellationToken.None);

        Assert.Equal(expectedExitCode, code);
    }

    private static CommandContext CreateContext() => new([], new FakeRemainingArguments(), "test", null);

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private sealed class InMemoryTokenStore : ITokenStore
    {
        public InMemoryTokenStore(string? initial = null) => Token = initial;
        public string? Token { get; private set; }
        public Task<string?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(Token);
        public Task SetAsync(string token, CancellationToken cancellationToken = default) { Token = token; return Task.CompletedTask; }
        public Task DeleteAsync(CancellationToken cancellationToken = default) { Token = null; return Task.CompletedTask; }
    }

    private sealed class FakeRemainingArguments : IRemainingArguments
    {
        public ILookup<string, string?> Parsed => Enumerable.Empty<string>().ToLookup(x => x, x => (string?)null);
        public IReadOnlyList<string> Raw => Array.Empty<string>();
    }

    private sealed class FakeSecretConsole : IAnsiConsole
    {
        private readonly Queue<string> _responses;
        private readonly StringBuilder _output = new();
        public FakeSecretConsole(params string[] responses) => _responses = new Queue<string>(responses);
        public string Output => _output.ToString();
        public Profile Profile => AnsiConsole.Profile;
        public IAnsiConsoleCursor Cursor => AnsiConsole.Cursor;
        public IAnsiConsoleInput Input => new FakeInput(_responses);
        public IExclusivityMode ExclusivityMode => AnsiConsole.Console.ExclusivityMode;
        public RenderPipeline Pipeline => AnsiConsole.Console.Pipeline;
        public void Clear(bool home) { }
        public void Write(IRenderable renderable)
        {
            var options = RenderOptions.Create(this);
            foreach (var segment in renderable.Render(options, 120))
            {
                _output.Append(segment.Text);
            }
        }
        public void Write(string value) => _output.Append(value);
        public void WriteAnsi(Action<AnsiWriter> action) { }
    }

    private sealed class FakeInput : IAnsiConsoleInput
    {
        private readonly Queue<string> _responses;
        public FakeInput(Queue<string> responses) => _responses = responses;
        public bool IsKeyAvailable() => _responses.Count > 0;
        public ConsoleKeyInfo? ReadKey(bool intercept)
        {
            if (_responses.Count == 0) return null;
            var current = _responses.Peek();
            if (current.Length == 0)
            {
                _responses.Dequeue();
                return new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false);
            }
            var ch = current[0];
            _responses.Dequeue();
            var rest = current[1..];
            var items = _responses.ToArray();
            _responses.Clear();
            _responses.Enqueue(rest);
            foreach (var item in items) _responses.Enqueue(item);
            return new ConsoleKeyInfo(ch, ConsoleKey.A, false, false, false);
        }
        public Task<ConsoleKeyInfo?> ReadKeyAsync(bool intercept, CancellationToken cancellationToken) => Task.FromResult(ReadKey(intercept));
    }
}
