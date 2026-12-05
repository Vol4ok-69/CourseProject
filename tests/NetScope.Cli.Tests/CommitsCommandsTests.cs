using System.Net;
using System.Net.Sockets;
using System.Text;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Commands.Commits;
using NetScope.Cli.Common;
using NetScope.Cli.Security;
using Spectre.Console.Cli;
using Xunit;

namespace NetScope.Cli.Tests;

[Collection("ConsoleTests")]
public sealed class CommitsCommandsTests : IDisposable
{
    private readonly HttpListener _listener;
    private readonly string _baseUrl;
    private readonly CancellationTokenSource _serverCts = new();
    private readonly Task _serverTask;

    private string? _lastMethod;
    private string? _lastPath;
    private string? _lastQuery;
    private string? _lastBody;
    private string? _lastAuth;
    private int _nextStatusCode = 200;
    private string _nextResponseBody = "{}";
    private int _requestCount;
    private TaskCompletionSource<bool>? _requestReceived;
    private TaskCompletionSource<bool>? _allowResponse;

    public CommitsCommandsTests()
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
                _lastQuery = ctx.Request.Url?.Query;
                _lastAuth = ctx.Request.Headers["Authorization"];
                using (var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                {
                    _lastBody = await sr.ReadToEndAsync(_serverCts.Token);
                }

                _requestReceived?.TrySetResult(true);
                if (_allowResponse is not null)
                {
                    await _allowResponse.Task.WaitAsync(_serverCts.Token);
                }

                ctx.Response.StatusCode = _nextStatusCode;
                ctx.Response.ContentType = "application/json";
                var bytes = Encoding.UTF8.GetBytes(_nextResponseBody);
                await ctx.Response.OutputStream.WriteAsync(bytes, _serverCts.Token);
                ctx.Response.Close();
            }
        });
    }

    public void Dispose()
    {
        _allowResponse?.TrySetCanceled();
        _serverCts.Cancel();
        _listener.Stop();
        try
        {
            _serverTask.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
        }
        catch (HttpListenerException)
        {
        }
        finally
        {
            _serverCts.Dispose();
        }
    }

    [Theory]
    [InlineData("table")]
    [InlineData("json")]
    public async Task ListCommand_ReturnsCommits_WithPagination(string format)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = "{\"items\":[{\"id\":1,\"projectId\":4,\"commitHash\":\"abcdef1\",\"commitDate\":\"2026-12-02T10:30:00Z\"}],\"page\":2,\"pageSize\":50,\"totalCount\":101}";

        var cmd = new CommitsListCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsListCommandSettings
        {
            ApiUrl = _baseUrl,
            ProjectId = "4",
            Page = 2,
            PageSize = 50,
            OutputFormat = format
        }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("GET", _lastMethod);
        Assert.Equal("/api/projects/4/commits", _lastPath);
        Assert.Equal("?page=2&pageSize=50", _lastQuery);
        Assert.Equal("Bearer jwt-1", _lastAuth);
    }

    [Fact]
    public async Task ListCommand_EmptyPage_ReturnsSuccess()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = "{\"items\":[],\"page\":1,\"pageSize\":20,\"totalCount\":0}";

        var cmd = new CommitsListCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsListCommandSettings { ApiUrl = _baseUrl, ProjectId = "4" }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
    }

    [Theory]
    [InlineData(400, ExitCodes.ApiError)]
    [InlineData(401, ExitCodes.AuthenticationFailed)]
    [InlineData(403, ExitCodes.Forbidden)]
    [InlineData(404, ExitCodes.NotFound)]
    public async Task ListCommand_HttpErrors_MapCorrectly(int status, int expectedExitCode)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = status;
        _nextResponseBody = "{}";

        var cmd = new CommitsListCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsListCommandSettings { ApiUrl = _baseUrl, ProjectId = "4" }, CancellationToken.None);

        Assert.Equal(expectedExitCode, code);
    }

    [Fact]
    public async Task ListCommand_InvalidJson_ReturnsApiError()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = "{bad-json";

        var cmd = new CommitsListCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsListCommandSettings { ApiUrl = _baseUrl, ProjectId = "4" }, CancellationToken.None);

        Assert.Equal(ExitCodes.ApiError, code);
    }

    [Fact]
    public async Task GetCommand_ValidIds_ReturnsCommit()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = "{\"id\":15,\"projectId\":1,\"commitHash\":\"abcdef1234567\",\"commitDate\":\"2026-12-02T10:30:00Z\"}";

        var cmd = new CommitsGetCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsGetCommandSettings { ApiUrl = _baseUrl, ProjectId = "1", CommitId = "15" }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("GET", _lastMethod);
        Assert.Equal("/api/projects/1/commits/15", _lastPath);
    }

    [Theory]
    [InlineData(401, ExitCodes.AuthenticationFailed)]
    [InlineData(403, ExitCodes.Forbidden)]
    [InlineData(404, ExitCodes.NotFound)]
    public async Task GetCommand_HttpErrors_MapCorrectly(int status, int expectedExitCode)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = status;
        _nextResponseBody = "{}";

        var cmd = new CommitsGetCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsGetCommandSettings { ApiUrl = _baseUrl, ProjectId = "1", CommitId = "15" }, CancellationToken.None);

        Assert.Equal(expectedExitCode, code);
    }

    [Theory]
    [InlineData("table")]
    [InlineData("json")]
    public async Task CreateCommand_ValidInput_SendsPost201(string format)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 201;
        _nextResponseBody = "{\"id\":20,\"projectId\":1,\"commitHash\":\"abcdef1234567\",\"commitDate\":\"2026-12-02T10:30:00Z\"}";

        var cmd = new CommitsCreateCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsCreateCommandSettings
        {
            ApiUrl = _baseUrl,
            ProjectId = "1",
            CommitUrl = "https://github.com/owner/repo/commit/abcdef1234567",
            OutputFormat = format
        }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("POST", _lastMethod);
        Assert.Equal("/api/projects/1/commits", _lastPath);
        Assert.Contains("\"commitUrl\":\"https://github.com/owner/repo/commit/abcdef1234567\"", _lastBody);
    }

    [Theory]
    [InlineData(400, ExitCodes.ApiError)]
    [InlineData(401, ExitCodes.AuthenticationFailed)]
    [InlineData(403, ExitCodes.Forbidden)]
    [InlineData(404, ExitCodes.NotFound)]
    [InlineData(409, ExitCodes.Conflict)]
    public async Task CreateCommand_HttpErrors_MapCorrectly(int status, int expectedExitCode)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = status;
        _nextResponseBody = "{}";

        var cmd = new CommitsCreateCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsCreateCommandSettings
        {
            ApiUrl = _baseUrl,
            ProjectId = "1",
            CommitUrl = "https://github.com/owner/repo/commit/abcdef1"
        }, CancellationToken.None);

        Assert.Equal(expectedExitCode, code);
    }

    [Theory]
    [InlineData("0", 1, 20)]
    [InlineData("", 1, 20)]
    [InlineData("1", 0, 20)]
    [InlineData("1", 1, 0)]
    public async Task ListCommand_InvalidArgs_RejectedBeforeHttp(string projectId, int page, int pageSize)
    {
        var before = _requestCount;
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new CommitsListCommand(factory);

        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsListCommandSettings
        {
            ApiUrl = _baseUrl,
            ProjectId = projectId,
            Page = page,
            PageSize = pageSize
        }, CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Equal(before, _requestCount);
    }

    [Theory]
    [InlineData("0", "1")]
    [InlineData("", "1")]
    [InlineData("1", "0")]
    [InlineData("1", "")]
    public async Task GetCommand_InvalidIds_RejectedBeforeHttp(string projectId, string commitId)
    {
        var before = _requestCount;
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new CommitsGetCommand(factory);

        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsGetCommandSettings
        {
            ApiUrl = _baseUrl,
            ProjectId = projectId,
            CommitId = commitId
        }, CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Equal(before, _requestCount);
    }

    [Theory]
    [InlineData("0", "https://github.com/owner/repo/commit/abcdef1")]
    [InlineData("", "https://github.com/owner/repo/commit/abcdef1")]
    [InlineData("1", "")]
    [InlineData("1", "   ")]
    [InlineData("1", "not-a-url")]
    [InlineData("1", "http://github.com/owner/repo/commit/abcdef1")]
    [InlineData("1", "https://gitlab.com/owner/repo/commit/abcdef1")]
    [InlineData("1", "https://github.com/owner/repo/pull/123")]
    [InlineData("1", "https://github.com/owner/repo/commit/nothex!")]
    [InlineData("1", "https://github.com:8443/owner/repo/commit/abcdef1")]
    [InlineData("1", "https://user:pass@github.com/owner/repo/commit/abcdef1")]
    [InlineData("1", "https://github.com/owner/repo/commit/abcdef1?w=1")]
    [InlineData("1", "https://github.com/owner/repo/commit/abcdef1#diff")]
    public async Task CreateCommand_InvalidArgs_RejectedBeforeHttp(string projectId, string commitUrl)
    {
        var before = _requestCount;
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new CommitsCreateCommand(factory);

        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsCreateCommandSettings
        {
            ApiUrl = _baseUrl,
            ProjectId = projectId,
            CommitUrl = commitUrl
        }, CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Equal(before, _requestCount);
    }

    [Fact]
    public async Task CreateCommand_Cancelled_ReturnsInterrupted()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var cmd = new CommitsCreateCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsCreateCommandSettings
        {
            ApiUrl = _baseUrl,
            ProjectId = "1",
            CommitUrl = "https://github.com/owner/repo/commit/abcdef1"
        }, cts.Token);

        Assert.Equal(ExitCodes.Interrupted, code);
    }

    [Theory]
    [InlineData("https://github.com/owner/repo/commit/abcdef1")]
    [InlineData("https://github.com/owner/repo/commit/1234567890abcdef")]
    public async Task CreateCommand_PreservesCommitUrlInJson(string commitUrl)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 201;
        _nextResponseBody = "{\"id\":21,\"projectId\":1,\"commitHash\":\"abcdef1\",\"commitDate\":\"2026-12-02T10:30:00Z\"}";

        var cmd = new CommitsCreateCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsCreateCommandSettings
        {
            ApiUrl = _baseUrl,
            ProjectId = "1",
            CommitUrl = commitUrl
        }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        using var doc = System.Text.Json.JsonDocument.Parse(_lastBody!);
        var actualUrl = doc.RootElement.GetProperty("commitUrl").GetString();
        Assert.Equal(commitUrl, actualUrl);
    }

    [Fact]
    public async Task GetCommand_InvalidJson_ReturnsApiError()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = "{bad-json";

        var cmd = new CommitsGetCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsGetCommandSettings { ApiUrl = _baseUrl, ProjectId = "1", CommitId = "15" }, CancellationToken.None);

        Assert.Equal(ExitCodes.ApiError, code);
    }

    [Fact]
    public async Task CreateCommand_InvalidJson_ReturnsApiError()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 201;
        _nextResponseBody = "{bad-json";

        var cmd = new CommitsCreateCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new CommitsCreateCommandSettings
        {
            ApiUrl = _baseUrl,
            ProjectId = "1",
            CommitUrl = "https://github.com/owner/repo/commit/abcdef1"
        }, CancellationToken.None);

        Assert.Equal(ExitCodes.ApiError, code);
    }

    [Fact]
    public async Task CreateCommand_InFlightCancellation_ReturnsInterrupted()
    {
        _requestReceived = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _allowResponse = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        using var cts = new CancellationTokenSource();

        var cmd = new CommitsCreateCommand(factory);
        var task = cmd.ExecuteAsync(CreateContext(), new CommitsCreateCommandSettings
        {
            ApiUrl = _baseUrl,
            ProjectId = "1",
            CommitUrl = "https://github.com/owner/repo/commit/abcdef1"
        }, cts.Token);

        await _requestReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();

        var code = await task;
        Assert.Equal(ExitCodes.Interrupted, code);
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

    [Fact]
    public void CommitOutput_TableAndJson_FormatsListAndSingleCommitCorrectly()
    {
        var originalOut = Console.Out;
        var originalAnsiConsole = Spectre.Console.AnsiConsole.Console;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        Spectre.Console.AnsiConsole.Console = Spectre.Console.AnsiConsole.Create(
            new Spectre.Console.AnsiConsoleSettings { Out = new Spectre.Console.AnsiConsoleOutput(writer) });

        var longMessage = new string('x', 80);
        var commit = new NetScope.Cli.Api.Contracts.CommitDto
        {
            Id = 10,
            ProjectId = 2,
            CommitHash = "abcdef1",
            CommitDate = new DateTimeOffset(2026, 12, 2, 10, 30, 0, TimeSpan.Zero),
            Message = longMessage,
            GitHubUrl = "https://github.com/a/b/commit/abcdef1"
        };

        try
        {
            CommitOutput.WriteList("table", new NetScope.Cli.Api.Contracts.CommitDtoPagedResultDto
            {
                Items = [commit],
                Page = 1,
                PageSize = 20,
                TotalCount = 1
            });
            var listOutput = writer.ToString();
            Assert.Contains("Message", listOutput);
            Assert.Contains("GitHubUrl", listOutput);
            Assert.DoesNotContain(longMessage, listOutput);

            writer.GetStringBuilder().Clear();
            CommitOutput.WriteList("json", new NetScope.Cli.Api.Contracts.CommitDtoPagedResultDto
            {
                Items = [commit],
                Page = 1,
                PageSize = 20,
                TotalCount = 1
            });
            Assert.Contains(longMessage, writer.ToString());

            writer.GetStringBuilder().Clear();
            CommitOutput.WriteCommit("table", commit);
            var singleOutput = writer.ToString();
            Assert.DoesNotContain("Field", singleOutput);
            Assert.Contains("Id: 10", singleOutput);
            Assert.Contains($"Message: {longMessage}", singleOutput);
            Assert.Contains("GitHubUrl: https://github.com/a/b/commit/abcdef1", singleOutput);
        }
        finally
        {
            Spectre.Console.AnsiConsole.Console = originalAnsiConsole;
            Console.SetOut(originalOut);
        }
    }
}
