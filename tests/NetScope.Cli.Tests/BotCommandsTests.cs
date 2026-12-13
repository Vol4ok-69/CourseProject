using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Commands.Bot;
using NetScope.Cli.Common;
using NetScope.Cli.Security;
using Spectre.Console;
using Spectre.Console.Cli;
using Spectre.Console.Rendering;
using Xunit;

namespace NetScope.Cli.Tests;

[Collection("ConsoleTests")]
public sealed class BotCommandsTests : IDisposable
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
    private int _requestCount;

    public BotCommandsTests()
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
                if (_nextStatusCode != 204)
                {
                    ctx.Response.ContentType = "application/json";
                    var bytes = Encoding.UTF8.GetBytes(_nextResponseBody);
                    await ctx.Response.OutputStream.WriteAsync(bytes, _serverCts.Token);
                }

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
    [InlineData("table", "https://t.me/NetScopeBot?start=tok123")]
    [InlineData("table", null)]
    [InlineData("json", "https://t.me/NetScopeBot?start=tok123")]
    [InlineData("json", null)]
    public async Task LinkCommand_Created_ReturnsSuccessAndFormatsOutput(string format, string? deepLink)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 201;
        _nextResponseBody = JsonSerializer.Serialize(new
        {
            token = "tok123",
            expiresAt = "2026-12-13T10:05:00Z",
            deepLink
        });

        var cmd = new BotLinkCommand(factory);
        var (code, stdout) = await CaptureStdoutAsync(() =>
            cmd.ExecuteAsync(CreateContext(), new BotCommandSettings { ApiUrl = _baseUrl, OutputFormat = format }, CancellationToken.None));

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("POST", _lastMethod);
        Assert.Equal("/api/auth/me/bot/link-token", _lastPath);
        Assert.Equal("Bearer jwt-1", _lastAuth);

        if (format == "json")
        {
            using var doc = JsonDocument.Parse(stdout);
            Assert.Equal("tok123", doc.RootElement.GetProperty("token").GetString());
        }
        else
        {
            Assert.Contains("tok123", stdout, StringComparison.Ordinal);
            Assert.Contains("/start tok123", stdout, StringComparison.Ordinal);
            if (deepLink is not null)
            {
                Assert.Contains(deepLink, stdout, StringComparison.Ordinal);
            }
            else
            {
                Assert.DoesNotContain("Ссылка для привязки:", stdout, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData(401, ExitCodes.AuthenticationFailed)]
    [InlineData(404, ExitCodes.NotFound)]
    public async Task LinkCommand_HttpErrors_MapToExpectedExitCodes(int status, int expectedExitCode)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = status;
        _nextResponseBody = "{}";

        var cmd = new BotLinkCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new BotCommandSettings { ApiUrl = _baseUrl }, CancellationToken.None);

        Assert.Equal(expectedExitCode, code);
    }

    [Fact]
    public async Task LinkCommand_NoLocalToken_ReturnsAuthenticationFailedWithoutHttp()
    {
        var before = _requestCount;
        var factory = new CliApiClientFactory(new InMemoryTokenStore(null));

        var cmd = new BotLinkCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new BotCommandSettings { ApiUrl = _baseUrl }, CancellationToken.None);

        Assert.Equal(ExitCodes.AuthenticationFailed, code);
        Assert.Equal(before, _requestCount);
    }

    [Theory]
    [InlineData("table", true)]
    [InlineData("table", false)]
    [InlineData("json", true)]
    [InlineData("json", false)]
    public async Task StatusCommand_Ok_ReturnsSuccessAndFormatsOutput(string format, bool isLinked)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = JsonSerializer.Serialize(new
        {
            isLinked,
            botUsername = isLinked ? "tg_user" : null,
            isNotificationsEnabled = isLinked,
            linkedAt = isLinked ? "2026-12-13T10:00:00Z" : null
        });

        var cmd = new BotStatusCommand(factory);
        var (code, stdout) = await CaptureStdoutAsync(() =>
            cmd.ExecuteAsync(CreateContext(), new BotCommandSettings { ApiUrl = _baseUrl, OutputFormat = format }, CancellationToken.None));

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("GET", _lastMethod);
        Assert.Equal("/api/auth/me/bot", _lastPath);
        Assert.Equal("Bearer jwt-1", _lastAuth);

        if (format == "json")
        {
            using var doc = JsonDocument.Parse(stdout);
            Assert.Equal(isLinked, doc.RootElement.GetProperty("isLinked").GetBoolean());
        }
        else
        {
            Assert.Contains(isLinked ? "Привязан" : "Не привязан", stdout, StringComparison.Ordinal);
            if (isLinked)
            {
                Assert.Contains("tg_user", stdout, StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData(401, ExitCodes.AuthenticationFailed)]
    [InlineData(404, ExitCodes.NotFound)]
    public async Task StatusCommand_HttpErrors_MapToExpectedExitCodes(int status, int expectedExitCode)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = status;
        _nextResponseBody = "{}";

        var cmd = new BotStatusCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new BotCommandSettings { ApiUrl = _baseUrl }, CancellationToken.None);

        Assert.Equal(expectedExitCode, code);
    }

    [Theory]
    [InlineData(true, "table")]
    [InlineData(false, "table")]
    [InlineData(true, "json")]
    [InlineData(false, "json")]
    public async Task NotificationsToggleCommands_SendExpectedBodyAndOutput(bool enable, string format)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = JsonSerializer.Serialize(new
        {
            isLinked = true,
            botUsername = "tg_user",
            isNotificationsEnabled = enable,
            linkedAt = "2026-12-13T10:00:00Z"
        });

        CommandContext ctx = CreateContext();
        BotCommandSettings settings = new() { ApiUrl = _baseUrl, OutputFormat = format };

        var (code, stdout) = await CaptureStdoutAsync(() => enable
            ? new BotNotificationsEnableCommand(factory).ExecuteAsync(ctx, settings, CancellationToken.None)
            : new BotNotificationsDisableCommand(factory).ExecuteAsync(ctx, settings, CancellationToken.None));

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("PUT", _lastMethod);
        Assert.Equal("/api/auth/me/bot/notifications", _lastPath);
        Assert.Equal("Bearer jwt-1", _lastAuth);

        using (var bodyDoc = JsonDocument.Parse(_lastBody!))
        {
            Assert.Equal(enable, bodyDoc.RootElement.GetProperty("isEnabled").GetBoolean());
        }

        if (format == "json")
        {
            using var doc = JsonDocument.Parse(stdout);
            Assert.Equal(enable, doc.RootElement.GetProperty("isNotificationsEnabled").GetBoolean());
        }
        else
        {
            Assert.Contains(enable ? "включены" : "отключены", stdout, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData(401, ExitCodes.AuthenticationFailed)]
    [InlineData(404, ExitCodes.NotFound)]
    public async Task NotificationsToggleCommands_HttpErrors_MapToExpectedExitCodes(int status, int expectedExitCode)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = status;
        _nextResponseBody = status == 404
            ? """{"title":"Ресурс не найден","detail":"Привязка не найдена.","code":"BOT_ACCOUNT_NOT_FOUND"}"""
            : "{}";

        var cmd = new BotNotificationsEnableCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new BotCommandSettings { ApiUrl = _baseUrl }, CancellationToken.None);

        Assert.Equal(expectedExitCode, code);
    }

    [Theory]
    [InlineData("table")]
    [InlineData("json")]
    public async Task UnlinkCommand_WithYes_SendsDeleteAndReturnsSuccess(string format)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 204;

        var cmd = new BotUnlinkCommand(factory);
        var (code, stdout) = await CaptureStdoutAsync(() =>
            cmd.ExecuteAsync(CreateContext(), new BotUnlinkCommandSettings { ApiUrl = _baseUrl, OutputFormat = format, Confirm = true }, CancellationToken.None));

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("DELETE", _lastMethod);
        Assert.Equal("/api/auth/me/bot", _lastPath);
        Assert.Equal("Bearer jwt-1", _lastAuth);

        if (format == "json")
        {
            using var doc = JsonDocument.Parse(stdout);
            Assert.Equal("unlinked", doc.RootElement.GetProperty("status").GetString());
        }
        else
        {
            Assert.Contains("отвязан", stdout, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task UnlinkCommand_InteractiveDecline_DoesNotSendHttpAndReturnsSuccess()
    {
        var before = _requestCount;
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var console = new FakeAnswerConsole("n", "");

        var cmd = new BotUnlinkCommand(factory, console);
        var (code, stdout) = await CaptureStdoutAsync(() =>
            cmd.ExecuteAsync(CreateContext(), new BotUnlinkCommandSettings { ApiUrl = _baseUrl, Confirm = false }, CancellationToken.None));

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal(before, _requestCount);
        Assert.Contains("отменена", stdout, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(401, ExitCodes.AuthenticationFailed)]
    [InlineData(404, ExitCodes.NotFound)]
    public async Task UnlinkCommand_HttpErrors_MapToExpectedExitCodes(int status, int expectedExitCode)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = status;
        _nextResponseBody = "{}";

        var cmd = new BotUnlinkCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new BotUnlinkCommandSettings { ApiUrl = _baseUrl, Confirm = true }, CancellationToken.None);

        Assert.Equal(expectedExitCode, code);
    }

    private static async Task<(int ExitCode, string StdOut)> CaptureStdoutAsync(Func<Task<int>> action)
    {
        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var exitCode = await action();
            return (exitCode, writer.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }

    private static CommandContext CreateContext()
        => new([], new FakeRemainingArguments(), "bot", null);

    private static int GetFreePort()
    {
        using var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        return ((IPEndPoint)tcp.LocalEndpoint).Port;
    }

    private sealed class InMemoryTokenStore(string? initial = null) : ITokenStore
    {
        public string? Token { get; private set; } = initial;
        public Task<string?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(Token);
        public Task SetAsync(string token, CancellationToken cancellationToken = default) { Token = token; return Task.CompletedTask; }
        public Task DeleteAsync(CancellationToken cancellationToken = default) { Token = null; return Task.CompletedTask; }
    }

    private sealed class FakeRemainingArguments : IRemainingArguments
    {
        public ILookup<string, string?> Parsed => Enumerable.Empty<string>().ToLookup(x => x, x => (string?)null);
        public IReadOnlyList<string> Raw => Array.Empty<string>();
    }

    private sealed class FakeAnswerConsole(params string[] responses) : IAnsiConsole
    {
        private readonly Queue<string> _responses = new(responses);
        public Profile Profile => AnsiConsole.Profile;
        public IAnsiConsoleCursor Cursor => AnsiConsole.Cursor;
        public IAnsiConsoleInput Input => new FakeInput(_responses);
        public IExclusivityMode ExclusivityMode => AnsiConsole.Console.ExclusivityMode;
        public RenderPipeline Pipeline => AnsiConsole.Console.Pipeline;
        public void Clear(bool home) { }
        public void Write(IRenderable renderable) { }
        public void Write(string value) { }
        public void WriteAnsi(Action<AnsiWriter> action) { }
    }

    private sealed class FakeInput(Queue<string> responses) : IAnsiConsoleInput
    {
        public bool IsKeyAvailable() => responses.Count > 0;

        public ConsoleKeyInfo? ReadKey(bool intercept)
        {
            if (responses.Count == 0) return null;
            var current = responses.Dequeue();
            if (current.Length == 0)
            {
                return new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false);
            }

            if (current.Length > 1)
            {
                responses.Enqueue(current[1..]);
            }

            return new ConsoleKeyInfo(current[0], ConsoleKey.N, false, false, false);
        }

        public Task<ConsoleKeyInfo?> ReadKeyAsync(bool intercept, CancellationToken cancellationToken)
            => Task.FromResult(ReadKey(intercept));
    }
}
