using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Commands.Admin.Projects;
using NetScope.Cli.Commands.Admin.Users;
using NetScope.Cli.Common;
using NetScope.Cli.Security;
using Spectre.Console;
using Spectre.Console.Cli;
using Spectre.Console.Rendering;
using Xunit;

namespace NetScope.Cli.Tests;

[Collection("ConsoleTests")]
public sealed class AdminCommandsTests : IAsyncLifetime, IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly ConcurrentQueue<(int StatusCode, string Body)> _responses = new();
    private readonly ConcurrentQueue<(string Method, string Path, string Query, string Body)> _requests = new();
    private readonly CancellationTokenSource _cts = new();
    private string _baseUrl = string.Empty;
    private Task? _serverTask;
    private int _disposed;

    public Task InitializeAsync()
    {
        var port = GetFreePort();
        _baseUrl = $"http://127.0.0.1:{port}/";
        _listener.Prefixes.Add(_baseUrl);
        _listener.Start();
        _serverTask = Task.Run(ListenLoopAsync);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _cts.Cancel();
        _listener.Stop();
        _listener.Close();
        if (_serverTask is not null)
        {
            await _serverTask;
        }
        _cts.Dispose();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _cts.Cancel();
        _listener.Stop();
        _listener.Close();
        _serverTask?.Wait(TimeSpan.FromSeconds(5));
        _cts.Dispose();
    }

    private async Task ListenLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await _listener.GetContextAsync();
            }
            catch (HttpListenerException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            string body;
            using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
            {
                body = await reader.ReadToEndAsync();
            }

            _requests.Enqueue((
                ctx.Request.HttpMethod,
                ctx.Request.Url?.AbsolutePath ?? string.Empty,
                ctx.Request.Url?.Query ?? string.Empty,
                body));

            var (statusCode, responseBody) = _responses.TryDequeue(out var next)
                ? next
                : (500, "{\"message\":\"No stubbed response\"}");

            ctx.Response.StatusCode = statusCode;
            ctx.Response.ContentType = "application/json";
            var bytes = Encoding.UTF8.GetBytes(responseBody);
            await ctx.Response.OutputStream.WriteAsync(bytes);
            ctx.Response.Close();
        }
    }

    // --- Admin Users List ---

    [Theory]
    [InlineData("table")]
    [InlineData("json")]
    public async Task AdminUsersList_DefaultPagination_CallsExpectedEndpoint(string format)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"items\":[{\"id\":1,\"username\":\"admin\",\"roleId\":1,\"roleName\":\"Admin\"}],\"totalCount\":1,\"page\":1,\"pageSize\":20}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AdminUsersListCommand(factory);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AdminUsersListCommandSettings { ApiUrl = _baseUrl, OutputFormat = format },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("GET", requests[0].Method);
        Assert.Equal("/api/admin/users", requests[0].Path);
        Assert.Equal("?page=1&pageSize=20", requests[0].Query);

        if (format == "json")
        {
            Assert.Contains("\"totalCount\":1", output.Text, StringComparison.Ordinal);
            Assert.Contains("\"page\":1", output.Text, StringComparison.Ordinal);
            Assert.Contains("\"pageSize\":20", output.Text, StringComparison.Ordinal);
            Assert.Contains("\"items\":", output.Text, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("admin", output.Text, StringComparison.Ordinal);
            Assert.Contains("Admin", output.Text, StringComparison.Ordinal);
            Assert.Contains("Page: 1, PageSize: 20, TotalCount: 1", output.Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AdminUsersList_CustomPagination_PassesQueryParameters()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"items\":[],\"totalCount\":0,\"page\":2,\"pageSize\":50}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AdminUsersListCommand(factory);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AdminUsersListCommandSettings { ApiUrl = _baseUrl, Page = 2, PageSize = 50, OutputFormat = "table" },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("No users found.", output.Text, StringComparison.Ordinal);
        Assert.Contains("Page: 2, PageSize: 50, TotalCount: 0", output.Text, StringComparison.Ordinal);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("?page=2&pageSize=50", requests[0].Query);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    public async Task AdminUsersList_InvalidPagination_RejectedBeforeHttp(int page, int pageSize)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AdminUsersListCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AdminUsersListCommandSettings { ApiUrl = _baseUrl, Page = page, PageSize = pageSize },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    // --- Admin Users Get ---

    [Theory]
    [InlineData("table")]
    [InlineData("json")]
    public async Task AdminUsersGet_ValidId_ReturnsUser(string format)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"id\":5,\"username\":\"alice\",\"roleId\":2,\"roleName\":\"User\"}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AdminUsersGetCommand(factory);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AdminUsersGetCommandSettings { ApiUrl = _baseUrl, Id = 5, OutputFormat = format },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("alice", output.Text, StringComparison.Ordinal);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("GET", requests[0].Method);
        Assert.Equal("/api/admin/users/5", requests[0].Path);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task AdminUsersGet_InvalidId_RejectedBeforeHttp(int id)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AdminUsersGetCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AdminUsersGetCommandSettings { ApiUrl = _baseUrl, Id = id },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    // --- Admin Users Update ---

    [Fact]
    public async Task AdminUsersUpdate_ValidInput_TrimsAndSendsPut()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"id\":5,\"username\":\"new-name\",\"roleId\":2,\"roleName\":\"User\"}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AdminUsersUpdateCommand(factory);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AdminUsersUpdateCommandSettings { ApiUrl = _baseUrl, Id = 5, Username = "  new-name  ", OutputFormat = "table" },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("new-name", output.Text, StringComparison.Ordinal);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("PUT", requests[0].Method);
        Assert.Equal("/api/admin/users/5", requests[0].Path);
        Assert.Contains("\"username\":\"new-name\"", requests[0].Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, "valid")]
    [InlineData(5, null)]
    [InlineData(5, "   ")]
    [InlineData(5, "ab")]
    public async Task AdminUsersUpdate_InvalidArguments_RejectedBeforeHttp(int id, string? username)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AdminUsersUpdateCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AdminUsersUpdateCommandSettings { ApiUrl = _baseUrl, Id = id, Username = username },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task AdminUsersUpdate_TooLongUsername_RejectedBeforeHttp()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AdminUsersUpdateCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AdminUsersUpdateCommandSettings { ApiUrl = _baseUrl, Id = 5, Username = new string('a', 51) },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    // --- Admin Users Role Set ---

    [Fact]
    public async Task AdminUsersRoleSet_ValidInput_SendsPut()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"id\":5,\"username\":\"alice\",\"roleId\":2,\"roleName\":\"Admin\"}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AdminUsersRoleSetCommand(factory);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AdminUsersRoleSetCommandSettings { ApiUrl = _baseUrl, Id = 5, RoleId = 2, OutputFormat = "table" },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("PUT", requests[0].Method);
        Assert.Equal("/api/admin/users/5/role", requests[0].Path);
        Assert.Contains("\"roleId\":2", requests[0].Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(5, 0)]
    [InlineData(5, -1)]
    public async Task AdminUsersRoleSet_InvalidArguments_RejectedBeforeHttp(int id, int roleId)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AdminUsersRoleSetCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AdminUsersRoleSetCommandSettings { ApiUrl = _baseUrl, Id = id, RoleId = roleId },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    // --- Admin Users Delete ---

    [Theory]
    [InlineData("table")]
    [InlineData("json")]
    public async Task AdminUsersDelete_WithYes_SendsDeleteAndOutputsConfirmation(string format)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((204, string.Empty));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AdminUsersDeleteCommand(factory);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AdminUsersDeleteCommandSettings { ApiUrl = _baseUrl, Id = 12, Confirm = true, OutputFormat = format },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("DELETE", requests[0].Method);
        Assert.Equal("/api/admin/users/12", requests[0].Path);

        if (format == "json")
        {
            Assert.Contains("\"status\":\"deleted\"", output.Text, StringComparison.Ordinal);
            Assert.Contains("\"id\":12", output.Text, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("Пользователь 12 удалён.", output.Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AdminUsersDelete_InteractiveDeclined_DoesNotSendHttp()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var testConsole = new StubInteractiveConsole("n\n");

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AdminUsersDeleteCommand(factory, testConsole);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AdminUsersDeleteCommandSettings { ApiUrl = _baseUrl, Id = 12, Confirm = false },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("Операция отменена.", output.Text, StringComparison.Ordinal);
        Assert.Empty(_requests);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-2)]
    public async Task AdminUsersDelete_InvalidId_RejectedBeforeHttp(int id)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AdminUsersDeleteCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AdminUsersDeleteCommandSettings { ApiUrl = _baseUrl, Id = id, Confirm = true },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task AdminUsersDelete_NonInteractiveWithoutYes_RejectedBeforeHttp()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AdminUsersDeleteCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AdminUsersDeleteCommandSettings { ApiUrl = _baseUrl, Id = 12, Confirm = false },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    // --- Admin Projects List ---

    [Theory]
    [InlineData("table")]
    [InlineData("json")]
    public async Task AdminProjectsList_WithoutOwner_CallsAllTrueEndpoint(string format)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"items\":[{\"id\":1,\"name\":\"ProjA\",\"ownerId\":2}],\"page\":1,\"pageSize\":20,\"totalCount\":1}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AdminProjectsListCommand(factory);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AdminProjectsListCommandSettings { ApiUrl = _baseUrl, OutputFormat = format },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("ProjA", output.Text, StringComparison.Ordinal);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("GET", requests[0].Method);
        Assert.Equal("/api/projects", requests[0].Path);
        Assert.Equal("?all=true&page=1&pageSize=20", requests[0].Query);
    }

    [Fact]
    public async Task AdminProjectsList_WithOwner_CallsOwnerEndpoint()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"items\":[{\"id\":3,\"name\":\"OwnerProj\",\"ownerId\":7}],\"page\":1,\"pageSize\":20,\"totalCount\":1}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AdminProjectsListCommand(factory);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AdminProjectsListCommandSettings { ApiUrl = _baseUrl, OwnerId = 7, OutputFormat = "table" },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("OwnerProj", output.Text, StringComparison.Ordinal);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("GET", requests[0].Method);
        Assert.Equal("/api/projects/owner/7", requests[0].Path);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-4)]
    public async Task AdminProjectsList_InvalidOwnerId_RejectedBeforeHttp(int ownerId)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AdminProjectsListCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AdminProjectsListCommandSettings { ApiUrl = _baseUrl, OwnerId = ownerId },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    // --- Error mapping ---

    [Theory]
    [InlineData(400, ExitCodes.ApiError)]
    [InlineData(401, ExitCodes.AuthenticationFailed)]
    [InlineData(403, ExitCodes.Forbidden)]
    [InlineData(404, ExitCodes.NotFound)]
    [InlineData(409, ExitCodes.Conflict)]
    public async Task AdminCommands_HttpErrors_ReturnExpectedExitCode(int statusCode, int expectedExitCode)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((statusCode, "{\"message\":\"Error\"}"));

        var cmd = new AdminUsersGetCommand(factory);
        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AdminUsersGetCommandSettings { ApiUrl = _baseUrl, Id = 5 },
            CancellationToken.None);

        Assert.Equal(expectedExitCode, code);
    }

    private static async Task<(int ExitCode, string Text)> RunWithCapturedOutAsync(Func<Task<int>> action)
    {
        var originalOut = Console.Out;
        var originalAnsiConsole = AnsiConsole.Console;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        AnsiConsole.Console = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(writer) });
        try
        {
            var exitCode = await action();
            return (exitCode, writer.ToString());
        }
        finally
        {
            AnsiConsole.Console = originalAnsiConsole;
            Console.SetOut(originalOut);
        }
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

    private sealed class StubInteractiveConsole(string input) : IAnsiConsole
    {
        private readonly IAnsiConsole _inner = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Interactive = InteractionSupport.Yes,
            Out = new AnsiConsoleOutput(TextWriter.Null)
        });

        public Profile Profile => _inner.Profile;
        public IAnsiConsoleCursor Cursor => _inner.Cursor;
        public IAnsiConsoleInput Input { get; } = new StubAnsiConsoleInput(input);
        public IExclusivityMode ExclusivityMode => _inner.ExclusivityMode;
        public RenderPipeline Pipeline => _inner.Pipeline;

        public void Clear(bool home) => _inner.Clear(home);
        public void Write(IRenderable renderable) => _inner.Write(renderable);
        public void WriteAnsi(Action<AnsiWriter> action) => _inner.WriteAnsi(action);
    }

    private sealed class StubAnsiConsoleInput(string text) : IAnsiConsoleInput
    {
        private readonly Queue<ConsoleKeyInfo> _keys = new(text.Select(c =>
            c == '\n'
                ? new ConsoleKeyInfo('\r', ConsoleKey.Enter, false, false, false)
                : new ConsoleKeyInfo(c, (ConsoleKey)char.ToUpperInvariant(c), false, false, false)));

        public bool IsKeyAvailable() => _keys.Count > 0;
        public ConsoleKeyInfo? ReadKey(bool intercept) => _keys.Count > 0 ? _keys.Dequeue() : null;
        public Task<ConsoleKeyInfo?> ReadKeyAsync(bool intercept, CancellationToken cancellationToken)
            => Task.FromResult(ReadKey(intercept));
    }
}
