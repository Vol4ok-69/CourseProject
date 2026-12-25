using System.Collections.Concurrent;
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
public sealed class AnalysesCommitCommandsTests : IAsyncLifetime, IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly ConcurrentQueue<(int StatusCode, string Body)> _responses = new();
    private readonly ConcurrentQueue<(string Method, string Path, string Query)> _requests = new();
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

            _requests.Enqueue((
                ctx.Request.HttpMethod,
                ctx.Request.Url?.AbsolutePath ?? string.Empty,
                ctx.Request.Url?.Query ?? string.Empty));

            var (statusCode, body) = _responses.TryDequeue(out var next)
                ? next
                : (500, "{\"message\":\"No stubbed response\"}");

            ctx.Response.StatusCode = statusCode;
            ctx.Response.ContentType = "application/json";
            var bytes = Encoding.UTF8.GetBytes(body);
            await ctx.Response.OutputStream.WriteAsync(bytes);
            ctx.Response.Close();
        }
    }

    // --- Run tests ---

    [Fact]
    public async Task CommitRun_WithoutWait_PostsToCommitEndpointAndReturnsSuccessWithoutLocation()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":42,\"commitId\":7,\"status\":\"Pending\",\"results\":[]}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesRunCommand(factory, NoDelay);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", OutputFormat = "table" },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("Analysis is pending execution.", output.Text, StringComparison.Ordinal);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("POST", requests[0].Method);
        Assert.Equal("/api/projects/4/commits/7/analyses", requests[0].Path);
    }

    [Theory]
    [InlineData("0", "1")]
    [InlineData("", "1")]
    [InlineData("1", "0")]
    [InlineData("1", "")]
    public async Task CommitRun_InvalidIds_RejectedBeforeHttp(string projectId, string commitId)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AnalysesRunCommand(factory, NoDelay);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = projectId, CommitId = commitId },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task CommitRun_MissingAnalysisDto_ReturnsApiError()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "null"));

        var cmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7" },
            CancellationToken.None);

        Assert.Equal(ExitCodes.ApiError, code);
    }

    [Theory]
    [InlineData("{\"commitId\":7,\"status\":\"Pending\"}")]
    [InlineData("{\"id\":0,\"commitId\":7,\"status\":\"Pending\"}")]
    [InlineData("{\"id\":-3,\"commitId\":7,\"status\":\"Pending\"}")]
    public async Task CommitRun_InvalidAnalysisId_ReturnsApiError(string json)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, json));

        var cmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7" },
            CancellationToken.None);

        Assert.Equal(ExitCodes.ApiError, code);
    }

    [Fact]
    public async Task CommitRun_WithWait_PollsPendingRunningCompleted()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":42,\"commitId\":7,\"status\":\"Pending\",\"results\":[]}"));
        _responses.Enqueue((200, "{\"id\":42,\"commitId\":7,\"status\":\"Running\",\"results\":[]}"));
        _responses.Enqueue((200, "{\"id\":42,\"commitId\":7,\"status\":\"Completed\",\"results\":[{\"id\":1,\"filePath\":\"Program.cs\",\"lineNumber\":10,\"rule\":\"SEC001\",\"message\":\"Issue\",\"severity\":\"Warning\",\"recommendation\":\"Fix\",\"analyzerType\":\"CSharp\"}]}"));

        var delays = new List<TimeSpan>();
        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesRunCommand(factory, (d, ct) => { delays.Add(d); return NoDelay(d, ct); });
            return cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", Wait = true, Full = true, OutputFormat = "table" },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Equal(2, delays.Count);
        Assert.All(delays, d => Assert.Equal(TimeSpan.FromSeconds(10), d));
        var requests = _requests.ToArray();
        Assert.Equal(3, requests.Length);
        Assert.Equal("POST", requests[0].Method);
        Assert.Equal("/api/projects/4/commits/7/analyses", requests[0].Path);
        Assert.Equal("GET", requests[1].Method);
        Assert.Equal("/api/projects/4/commits/7/analyses/42", requests[1].Path);
        Assert.Equal("GET", requests[2].Method);
        Assert.Equal("/api/projects/4/commits/7/analyses/42", requests[2].Path);
    }

    [Fact]
    public async Task CommitRun_WithWait_PollsPendingToFailed_ReturnsAnalysisFailed()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":42,\"commitId\":7,\"status\":\"Pending\",\"results\":[]}"));
        _responses.Enqueue((200, "{\"id\":42,\"commitId\":7,\"status\":\"Failed\",\"errorMessage\":\"Build failed\",\"results\":[]}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesRunCommand(factory, NoDelay);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", Wait = true, OutputFormat = "table" },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.AnalysisFailed, output.ExitCode);
        Assert.Contains("Analysis failed.", output.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("No findings detected.", output.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CommitRun_WithWait_UnknownStatus_ReturnsApiError()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":42,\"commitId\":7,\"status\":\"Pending\",\"results\":[]}"));
        _responses.Enqueue((200, "{\"id\":42,\"commitId\":7,\"status\":999,\"results\":[]}"));

        var cmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", Wait = true },
            CancellationToken.None);

        Assert.Equal(ExitCodes.ApiError, code);
    }

    [Fact]
    public async Task CommitRun_WithWait_PollingHttpError_ReturnsMappedError()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":42,\"commitId\":7,\"status\":\"Pending\",\"results\":[]}"));
        _responses.Enqueue((404, "{\"message\":\"Analysis not found\"}"));

        var cmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", Wait = true },
            CancellationToken.None);

        Assert.Equal(ExitCodes.NotFound, code);
    }

    [Fact]
    public async Task CommitRun_WithWait_PollingReturnsMismatchedAnalysisId_ReturnsApiErrorAndDoesNotOutputResults()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":42,\"commitId\":7,\"status\":\"Pending\",\"results\":[]}"));
        _responses.Enqueue((200, "{\"id\":43,\"commitId\":7,\"status\":\"Completed\",\"results\":[{\"id\":1,\"filePath\":\"Program.cs\",\"lineNumber\":10,\"rule\":\"SEC001\",\"message\":\"Mismatched finding\",\"severity\":\"Warning\",\"recommendation\":\"Fix\",\"analyzerType\":\"CSharp\"}]}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesRunCommand(factory, NoDelay);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", Wait = true, Full = true, OutputFormat = "table" },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.ApiError, output.ExitCode);
        Assert.DoesNotContain("Mismatched finding", output.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("SEC001", output.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CommitRun_WithWait_Cancelled_ReturnsApiError()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":42,\"commitId\":7,\"status\":\"Pending\",\"results\":[]}"));

        using var cts = new CancellationTokenSource();
        var cmd = new AnalysesRunCommand(factory, (_, ct) =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        });

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", Wait = true },
            cts.Token);

        Assert.Equal(130, code);
    }

    [Fact]
    public async Task CommitRun_ShortOrFullWithoutWait_RejectedBeforeHttp()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AnalysesRunCommand(factory, NoDelay);

        var codeShort = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", Short = true },
            CancellationToken.None);

        var codeFull = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", Full = true },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, codeShort);
        Assert.Equal(ExitCodes.InvalidArguments, codeFull);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task CommitRun_ShortAndFullTogether_RejectedBeforeHttp()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AnalysesRunCommand(factory, NoDelay);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", Wait = true, Short = true, Full = true },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task CommitRun_WaitWithShortAndJson_RejectedBeforeHttp()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AnalysesRunCommand(factory, NoDelay);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", Wait = true, Short = true, OutputFormat = "json" },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task CommitRun_JsonOutput_OutputsJson()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":42,\"commitId\":7,\"status\":\"Pending\",\"results\":[]}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesRunCommand(factory, NoDelay);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", OutputFormat = "json" },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("\"id\":42", output.Text, StringComparison.Ordinal);
    }

    // --- List tests ---

    [Theory]
    [InlineData("table")]
    [InlineData("json")]
    public async Task CommitList_DefaultPagination_CallsExpectedEndpoint(string format)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"items\":[{\"id\":1,\"commitId\":7,\"status\":\"Completed\",\"results\":[]}],\"page\":1,\"pageSize\":20,\"totalCount\":1}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesListCommand(factory);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesListCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", OutputFormat = format },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("GET", requests[0].Method);
        Assert.Equal("/api/projects/4/commits/7/analyses", requests[0].Path);
        Assert.Equal("?page=1&pageSize=20", requests[0].Query);
    }

    [Fact]
    public async Task CommitList_CustomPagination_PassesQueryParameters()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"items\":[],\"page\":2,\"pageSize\":50,\"totalCount\":0}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesListCommand(factory);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesListCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", Page = 2, PageSize = 50, OutputFormat = "table" },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("No analyses found.", output.Text, StringComparison.Ordinal);
        Assert.Contains("Page: 2, PageSize: 50, TotalCount: 0", output.Text, StringComparison.Ordinal);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("?page=2&pageSize=50", requests[0].Query);
    }

    [Theory]
    [InlineData("0", "7", 1, 20)]
    [InlineData("4", "0", 1, 20)]
    [InlineData("4", "7", 0, 20)]
    [InlineData("4", "7", 1, 0)]
    public async Task CommitList_InvalidArguments_RejectedBeforeHttp(string projectId, string commitId, int page, int pageSize)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AnalysesListCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesListCommandSettings { ApiUrl = _baseUrl, ProjectId = projectId, CommitId = commitId, Page = page, PageSize = pageSize },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task CommitList_HttpError_ReturnsMappedExitCode()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((404, "{\"message\":\"Commit not found\"}"));

        var cmd = new AnalysesListCommand(factory);
        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesListCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7" },
            CancellationToken.None);

        Assert.Equal(ExitCodes.NotFound, code);
    }

    [Fact]
    public async Task CommitList_NullResponseBody_ReturnsApiError()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "null"));

        var cmd = new AnalysesListCommand(factory);
        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesListCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7" },
            CancellationToken.None);

        Assert.Equal(ExitCodes.ApiError, code);
    }

    // --- Get tests ---

    [Fact]
    public async Task CommitGet_ValidIds_ReturnsAnalysis()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"id\":15,\"commitId\":7,\"status\":\"Completed\",\"results\":[]}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesGetCommand(factory);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesGetCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", AnalysisId = 15, Short = true, OutputFormat = "table" },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("No findings detected.", output.Text, StringComparison.Ordinal);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("GET", requests[0].Method);
        Assert.Equal("/api/projects/4/commits/7/analyses/15", requests[0].Path);
    }

    [Theory]
    [InlineData("0", "7", 15)]
    [InlineData("4", "0", 15)]
    [InlineData("4", "7", 0)]
    public async Task CommitGet_InvalidIds_RejectedBeforeHttp(string projectId, string commitId, int analysisId)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AnalysesGetCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesGetCommandSettings { ApiUrl = _baseUrl, ProjectId = projectId, CommitId = commitId, AnalysisId = analysisId },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task CommitGet_ShortAndFullTogether_RejectedBeforeHttp()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AnalysesGetCommand(factory);

        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesGetCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", AnalysisId = 15, Short = true, Full = true },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task CommitGet_HttpError_ReturnsMappedExitCode()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((404, "{\"message\":\"Analysis not found\"}"));

        var cmd = new AnalysesGetCommand(factory);
        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesGetCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", AnalysisId = 15 },
            CancellationToken.None);

        Assert.Equal(ExitCodes.NotFound, code);
    }

    [Fact]
    public async Task CommitGet_NullDto_ReturnsApiError()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "null"));

        var cmd = new AnalysesGetCommand(factory);
        var code = await cmd.ExecuteAsync(
            CreateContext(),
            new AnalysesGetCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", AnalysisId = 15 },
            CancellationToken.None);

        Assert.Equal(ExitCodes.ApiError, code);
    }

    [Fact]
    public async Task CommitGet_JsonOutput_OutputsJson()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"id\":15,\"commitId\":7,\"status\":\"Completed\",\"results\":[]}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesGetCommand(factory);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesGetCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", AnalysisId = 15, OutputFormat = "json" },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("\"id\":15", output.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CommitGet_Full_OutputsResults()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"id\":15,\"commitId\":7,\"status\":\"Completed\",\"results\":[{\"id\":1,\"filePath\":\"Program.cs\",\"lineNumber\":10,\"rule\":\"Rule001\",\"message\":\"Unused variable\",\"severity\":\"Warning\",\"recommendation\":\"Remove it\",\"analyzerType\":\"CSharp\"}]}"));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesGetCommand(factory);
            return cmd.ExecuteAsync(
                CreateContext(),
                new AnalysesGetCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "7", AnalysisId = 15, Full = true, OutputFormat = "table" },
                CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.DoesNotContain("No findings detected.", output.Text, StringComparison.Ordinal);
        Assert.Contains("Rule001", output.Text, StringComparison.Ordinal);
        Assert.Contains("Program.cs", output.Text, StringComparison.Ordinal);
        Assert.Contains("Unused variable", output.Text, StringComparison.Ordinal);
        Assert.Contains("Remove it", output.Text, StringComparison.Ordinal);
    }

    private static async Task<(int ExitCode, string Text)> RunWithCapturedOutAsync(Func<Task<int>> action)
    {
        var originalOut = Console.Out;
        var originalAnsiConsole = Spectre.Console.AnsiConsole.Console;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        Spectre.Console.AnsiConsole.Console = Spectre.Console.AnsiConsole.Create(
            new Spectre.Console.AnsiConsoleSettings
            {
                Out = new Spectre.Console.AnsiConsoleOutput(writer)
            });
        Spectre.Console.AnsiConsole.Console.Profile.Width = 200;
        try
        {
            var exitCode = await action();
            return (exitCode, writer.ToString());
        }
        finally
        {
            Spectre.Console.AnsiConsole.Console = originalAnsiConsole;
            Console.SetOut(originalOut);
        }
    }

    private static Task NoDelay(TimeSpan _, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.CompletedTask;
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
