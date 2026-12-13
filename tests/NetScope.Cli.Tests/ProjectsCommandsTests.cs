using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Commands.Projects;
using NetScope.Cli.Common;
using NetScope.Cli.Security;
using Spectre.Console.Cli;
using Xunit;

namespace NetScope.Cli.Tests;

[Collection("ConsoleTests")]
public sealed class ProjectsCommandsTests : IDisposable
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

    public ProjectsCommandsTests()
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

                if (_nextStatusCode != 204)
                {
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
    [InlineData("table")]
    [InlineData("json")]
    public async Task ListCommand_ReturnsProjects(string format)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = "{\"items\":[{\"id\":1,\"name\":\"ProjA\",\"repoUrl\":\"https://github.com/a/b\",\"ownerId\":10},{\"id\":2,\"name\":\"ProjB\",\"repoUrl\":\"https://github.com/c/d\",\"ownerId\":10}],\"page\":1,\"pageSize\":20,\"totalCount\":2}";

        var cmd = new ProjectsListCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new ProjectsListCommandSettings { ApiUrl = _baseUrl, OutputFormat = format }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("GET", _lastMethod);
        Assert.Equal("/api/projects", _lastPath);
        Assert.Equal("Bearer jwt-1", _lastAuth);
    }

    [Fact]
    public async Task ListCommand_EmptyList_ReturnsSuccess()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = "{\"items\":[],\"page\":1,\"pageSize\":20,\"totalCount\":0}";

        var cmd = new ProjectsListCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new ProjectsListCommandSettings { ApiUrl = _baseUrl }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
    }

    [Fact]
    public async Task GetCommand_ValidId_ReturnsProject()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = "{\"id\":4,\"name\":\"CourseProject\",\"repoUrl\":\"https://github.com/o/r\",\"ownerId\":1}";

        var cmd = new ProjectsGetCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new ProjectIdCommandSettings { ApiUrl = _baseUrl, Id = "4" }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("GET", _lastMethod);
        Assert.Equal("/api/projects/4", _lastPath);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("")]
    public async Task GetCommand_InvalidId_RejectedBeforeHttp(string id)
    {
        var before = _requestCount;
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new ProjectsGetCommand(factory);

        var code = await cmd.ExecuteAsync(CreateContext(), new ProjectIdCommandSettings { ApiUrl = _baseUrl, Id = id }, CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Equal(before, _requestCount);
    }

    [Fact]
    public async Task CreateCommand_ValidInput_SendsPost201()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 201;
        _nextResponseBody = "{\"id\":5,\"name\":\"NewProj\",\"repoUrl\":\"https://github.com/o/r\",\"ownerId\":1}";

        var cmd = new ProjectsCreateCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new ProjectsCreateCommandSettings
        {
            ApiUrl = _baseUrl,
            Name = "NewProj",
            RepoUrl = "https://github.com/o/r"
        }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("POST", _lastMethod);
        Assert.Equal("/api/projects", _lastPath);
        Assert.Contains("\"name\":\"NewProj\"", _lastBody);
        Assert.Contains("\"repoUrl\":\"https://github.com/o/r\"", _lastBody);
    }

    [Theory]
    [InlineData("", "https://github.com/o/r")]
    [InlineData("Proj", "")]
    public async Task CreateCommand_MissingArgs_RejectedBeforeHttp(string name, string repoUrl)
    {
        var before = _requestCount;
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new ProjectsCreateCommand(factory);

        var code = await cmd.ExecuteAsync(CreateContext(), new ProjectsCreateCommandSettings
        {
            ApiUrl = _baseUrl,
            Name = name,
            RepoUrl = repoUrl
        }, CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Equal(before, _requestCount);
    }

    [Fact]
    public async Task UpdateCommand_ValidInput_SendsPutWithoutGet()
    {
        var before = _requestCount;
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = "{\"id\":4,\"name\":\"Updated\",\"repoUrl\":\"https://github.com/o/r\",\"ownerId\":1}";

        var cmd = new ProjectsUpdateCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new ProjectsUpdateCommandSettings
        {
            ApiUrl = _baseUrl,
            Id = "4",
            Name = "Updated",
            RepoUrl = "https://github.com/o/r"
        }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal(before + 1, _requestCount);
        Assert.Equal("PUT", _lastMethod);
        Assert.Equal("/api/projects/4", _lastPath);
    }

    [Theory]
    [InlineData("", "https://github.com/o/r")]
    [InlineData("Updated", "")]
    [InlineData("", "")]
    public async Task UpdateCommand_MissingRequiredOption_RejectedBeforeHttp(string name, string repoUrl)
    {
        var before = _requestCount;
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new ProjectsUpdateCommand(factory);

        var code = await cmd.ExecuteAsync(CreateContext(), new ProjectsUpdateCommandSettings
        {
            ApiUrl = _baseUrl,
            Id = "4",
            Name = name,
            RepoUrl = repoUrl
        }, CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Equal(before, _requestCount);
    }

    [Fact]
    public async Task DeleteCommand_WithYes_SendsDelete204()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 204;

        var cmd = new ProjectsDeleteCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new ProjectsDeleteCommandSettings { ApiUrl = _baseUrl, Id = "4", Confirm = true }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("DELETE", _lastMethod);
        Assert.Equal("/api/projects/4", _lastPath);
    }

    [Fact]
    public async Task DeleteCommand_WithoutYesInNonInteractive_DoesNotSendDelete()
    {
        var before = _requestCount;
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new ProjectsDeleteCommand(factory);

        var code = await cmd.ExecuteAsync(CreateContext(), new ProjectsDeleteCommandSettings { ApiUrl = _baseUrl, Id = "4", Confirm = false }, CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Equal(before, _requestCount);
    }

    [Fact]
    public async Task SyncCommand_ValidId_SendsPostAndFormatsResult()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = 200;
        _nextResponseBody = "{\"added\":3,\"skipped\":1,\"alreadyCurrent\":false,\"historyClassification\":\"FastForward\"}";

        var cmd = new ProjectsSyncCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new ProjectIdCommandSettings { ApiUrl = _baseUrl, Id = "4", OutputFormat = "json" }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal("POST", _lastMethod);
        Assert.Equal("/api/projects/4/github/sync", _lastPath);
        Assert.Equal("Bearer jwt-1", _lastAuth);
    }

    [Theory]
    [InlineData("InitialSync", HistoryClassification.InitialSync)]
    [InlineData("FastForward", HistoryClassification.FastForward)]
    [InlineData("NonFastForwardHistory", HistoryClassification.NonFastForwardHistory)]
    public void HistoryClassification2_DeserializesValidEnumStrings(string jsonValue, HistoryClassification expected)
    {
        var json = $"{{\"historyClassification\":\"{jsonValue}\"}}";
        var dto = System.Text.Json.JsonSerializer.Deserialize<GitHubSyncResultDto>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));

        Assert.NotNull(dto);
        Assert.NotNull(dto!.HistoryClassification);
        Assert.Equal(expected, dto.HistoryClassification!.Value);
        Assert.Equal(jsonValue, dto.HistoryClassification.ToString());
    }

    [Fact]
    public void HistoryClassification2_DeserializesNull()
    {
        const string json = "{\"historyClassification\":null}";
        var dto = System.Text.Json.JsonSerializer.Deserialize<GitHubSyncResultDto>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));

        Assert.NotNull(dto);
        Assert.Null(dto!.HistoryClassification);
    }

    [Fact]
    public void ProjectOutput_Table_HidesOwnerIdInList_AndFormatsSingleAndSyncAsText()
    {
        var originalOut = Console.Out;
        var originalAnsiConsole = Spectre.Console.AnsiConsole.Console;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        Spectre.Console.AnsiConsole.Console = Spectre.Console.AnsiConsole.Create(
            new Spectre.Console.AnsiConsoleSettings { Out = new Spectre.Console.AnsiConsoleOutput(writer) });

        try
        {
            ProjectOutput.WriteList("table", new List<ProjectDto>
            {
                new() { Id = 1, Name = "ProjA", RepoUrl = "https://github.com/a/b", OwnerId = 42 }
            });
            var listOutput = writer.ToString();
            Assert.Contains("ProjA", listOutput);
            Assert.DoesNotContain("OwnerId", listOutput);

            writer.GetStringBuilder().Clear();
            ProjectOutput.WriteList("table", Array.Empty<ProjectDto>());
            Assert.Contains("No projects found.", writer.ToString());

            writer.GetStringBuilder().Clear();
            ProjectOutput.WriteProject("table", new ProjectDto { Id = 1, Name = "ProjA", RepoUrl = "https://github.com/a/b", OwnerId = 42 });
            var singleOutput = writer.ToString();
            Assert.DoesNotContain("Field", singleOutput);
            Assert.Contains("Id: 1", singleOutput);
            Assert.Contains("Name: ProjA", singleOutput);

            writer.GetStringBuilder().Clear();
            ProjectOutput.WriteSyncResult("table", new GitHubSyncResultDto
            {
                Added = 2,
                Skipped = 1,
                AlreadyCurrent = false,
                HistoryClassification = new HistoryClassification2 { Value = HistoryClassification.FastForward }
            });
            var syncOutput = writer.ToString();
            Assert.DoesNotContain("Field", syncOutput);
            Assert.Contains("GitHub sync completed.", syncOutput);
            Assert.Contains("Added: 2", syncOutput);
            Assert.Contains("HistoryClassification: FastForward", syncOutput);
        }
        finally
        {
            Spectre.Console.AnsiConsole.Console = originalAnsiConsole;
            Console.SetOut(originalOut);
        }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("999")]
    [InlineData("UnknownValue")]
    [InlineData("")]
    public void HistoryClassification2_RejectsNumericAndUnknownStrings(string invalidValue)
    {
        var json = $"{{\"historyClassification\":\"{invalidValue}\"}}";
        Assert.Throws<System.Text.Json.JsonException>(() =>
            System.Text.Json.JsonSerializer.Deserialize<GitHubSyncResultDto>(json, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
    }

    [Theory]
    [InlineData(400, ExitCodes.ApiError)]
    [InlineData(401, ExitCodes.AuthenticationFailed)]
    [InlineData(403, ExitCodes.Forbidden)]
    [InlineData(404, ExitCodes.NotFound)]
    [InlineData(409, ExitCodes.Conflict)]
    [InlineData(429, ExitCodes.ApiError)]
    public async Task SyncCommand_HttpErrors_MapCorrectly(int status, int expectedExitCode)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _nextStatusCode = status;
        _nextRetryAfter = status == 429 ? "30" : null;
        _nextResponseBody = "{}";

        var cmd = new ProjectsSyncCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new ProjectIdCommandSettings { ApiUrl = _baseUrl, Id = "4" }, CancellationToken.None);

        Assert.Equal(expectedExitCode, code);
        _nextRetryAfter = null;
    }

    [Fact]
    public async Task SyncCommand_Cancelled_ReturnsInterrupted()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var cmd = new ProjectsSyncCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new ProjectIdCommandSettings { ApiUrl = _baseUrl, Id = "4" }, cts.Token);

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
}
