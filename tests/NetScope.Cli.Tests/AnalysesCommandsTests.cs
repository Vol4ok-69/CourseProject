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
public sealed class AnalysesCommandsTests : IDisposable
{
    private readonly HttpListener _listener;
    private readonly string _baseUrl;
    private readonly CancellationTokenSource _serverCts = new();
    private readonly Task _serverTask;

    private readonly ConcurrentQueue<(int StatusCode, string Body, string? Location)> _responses = new();
    private readonly ConcurrentQueue<(string Method, string Path, string Body)> _requests = new();

    public AnalysesCommandsTests()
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

                string body;
                using (var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                {
                    body = await sr.ReadToEndAsync(_serverCts.Token);
                }

                _requests.Enqueue((ctx.Request.HttpMethod, ctx.Request.Url?.AbsolutePath ?? string.Empty, body));

                var (status, respBody, location) = _responses.TryDequeue(out var queued)
                    ? queued
                    : (200, "{}", null);

                ctx.Response.StatusCode = status;
                ctx.Response.ContentType = "application/json";
                if (location is not null)
                {
                    ctx.Response.Headers["Location"] = location;
                }

                var bytes = Encoding.UTF8.GetBytes(respBody);
                await ctx.Response.OutputStream.WriteAsync(bytes, _serverCts.Token);
                ctx.Response.Close();
            }
        });
    }

    public void Dispose()
    {
        _serverCts.Cancel();
        _listener.Stop();
        try { _serverTask.GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { }
        catch (HttpListenerException) { }
        finally { _serverCts.Dispose(); }
    }

    [Fact]
    public async Task RunCommand_WithoutCommit_SendsPost202AndReturnsSuccess()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":10,\"commitId\":5,\"status\":\"Pending\",\"createdAt\":\"2026-12-02T10:00:00Z\"}", "/api/projects/4/analyses/10"));

        var cmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4" }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("POST", requests[0].Method);
        Assert.Equal("/api/projects/4/analyses", requests[0].Path);
        Assert.DoesNotContain("commitId", requests[0].Body);
        Assert.DoesNotContain("commitHash", requests[0].Body);
    }

    [Fact]
    public async Task RunCommand_WithCommitId_UsesCommitEndpoint()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":10,\"commitId\":15,\"status\":\"Pending\"}", null));

        var cmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", CommitId = "15" }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("POST", requests[0].Method);
        Assert.Equal("/api/projects/4/commits/15/analyses", requests[0].Path);
    }

    [Theory]
    [InlineData("0", null)]
    [InlineData("", null)]
    [InlineData("4", "0")]
    [InlineData("4", "")]
    public async Task RunCommand_InvalidArgs_RejectedBeforeHttp(string projectId, string? commitId)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var cmd = new AnalysesRunCommand(factory, NoDelay);

        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = projectId, CommitId = commitId }, CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task RunCommand_WithoutWait_ShortOrFull_RejectedBeforeHttp(bool isShort, bool isFull)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var runCmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await runCmd.ExecuteAsync(
            CreateContext(),
            new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", Wait = false, Short = isShort, Full = isFull },
            CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task RunCommand_Wait_DetailModes_Succeed(bool isShort, bool isFull)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":10,\"status\":\"Pending\"}", "/api/projects/4/analyses/10"));
        _responses.Enqueue((200, "{\"id\":10,\"status\":\"Completed\",\"results\":[]}", null));

        var runCmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await runCmd.ExecuteAsync(
            CreateContext(),
            new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", Wait = true, Short = isShort, Full = isFull, OutputFormat = "table" },
            CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal(2, _requests.Count);
    }

    [Theory]
    [InlineData(400, ExitCodes.ApiError)]
    [InlineData(401, ExitCodes.AuthenticationFailed)]
    [InlineData(403, ExitCodes.Forbidden)]
    [InlineData(404, ExitCodes.NotFound)]
    [InlineData(409, ExitCodes.Conflict)]
    public async Task RunCommand_HttpErrors_MapCorrectly(int status, int expectedExitCode)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((status, "{}", null));

        var cmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4" }, CancellationToken.None);

        Assert.Equal(expectedExitCode, code);
    }

    [Theory]
    [InlineData(202, "{bad-json")]
    [InlineData(202, "{}")]
    [InlineData(202, "{\"id\":0}")]
    public async Task RunCommand_InvalidOrMissingIdResponse_ReturnsApiError(int status, string body)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((status, body, null));

        var cmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4" }, CancellationToken.None);

        Assert.Equal(ExitCodes.ApiError, code);
    }

    [Fact]
    public async Task RunCommand_Wait_PendingToRunningToCompleted_ReturnsSuccess()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":10,\"status\":\"Pending\"}", "/api/projects/4/analyses/10"));
        _responses.Enqueue((200, "{\"id\":10,\"status\":\"Pending\"}", null));
        _responses.Enqueue((200, "{\"id\":10,\"status\":\"Running\"}", null));
        _responses.Enqueue((200, "{\"id\":10,\"status\":\"Completed\"}", null));

        var cmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", Wait = true, OutputFormat = "json" }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        var requests = _requests.ToArray();
        Assert.Equal(4, requests.Length);
        Assert.Equal("POST", requests[0].Method);
        Assert.Equal("GET", requests[1].Method);
        Assert.Equal("/api/projects/4/analyses/10", requests[1].Path);
        Assert.Equal("GET", requests[2].Method);
        Assert.Equal("GET", requests[3].Method);
    }

    [Fact]
    public async Task RunCommand_Wait_PendingToFailed_ReturnsAnalysisFailed()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":10,\"status\":\"Pending\"}", "/api/projects/4/analyses/10"));
        _responses.Enqueue((200, "{\"id\":10,\"status\":\"Failed\",\"errorMessage\":\"Analyzer crashed\"}", null));

        var cmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", Wait = true }, CancellationToken.None);

        Assert.Equal(ExitCodes.AnalysisFailed, code);
        Assert.Equal(2, _requests.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://evil.example.com/api/projects/4/analyses/10")]
    [InlineData("/api/projects/4/other/10")]
    [InlineData("/api/projects/99/analyses/10")]
    [InlineData("/api/projects/4/analyses/99")]
    [InlineData("/api/projects/4/analyses/10?foo=bar")]
    [InlineData("/api/projects/4/analyses/10#frag")]
    public async Task RunCommand_Wait_MissingOrInvalidLocation_ReturnsApiError(string? location)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":10,\"status\":\"Pending\"}", location));

        var cmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", Wait = true }, CancellationToken.None);

        Assert.Equal(ExitCodes.ApiError, code);
        Assert.Single(_requests);
    }

    [Fact]
    public async Task RunCommand_Wait_ImmediateCompleted_StopsPollingAndRecordsInterval()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":10,\"status\":\"Pending\"}", "/api/projects/4/analyses/10"));
        _responses.Enqueue((200, "{\"id\":10,\"status\":\"Completed\"}", null));

        var recordedDelays = new List<TimeSpan>();
        var cmd = new AnalysesRunCommand(factory, (delay, ct) =>
        {
            recordedDelays.Add(delay);
            return Task.CompletedTask;
        });

        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", Wait = true }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        Assert.Equal(2, _requests.Count);
        Assert.Single(recordedDelays);
        Assert.Equal(TimeSpan.FromSeconds(10), recordedDelays[0]);
    }

    [Fact]
    public async Task RunCommand_Wait_ImmediateFailed_StopsPolling()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":10,\"status\":\"Pending\"}", "/api/projects/4/analyses/10"));
        _responses.Enqueue((200, "{\"id\":10,\"status\":\"Failed\",\"errorMessage\":\"Boom\"}", null));

        var cmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", Wait = true }, CancellationToken.None);

        Assert.Equal(ExitCodes.AnalysisFailed, code);
        Assert.Equal(2, _requests.Count);
    }

    [Theory]
    [InlineData(200, "{\"id\":10,\"status\":999}", ExitCodes.ApiError)]
    [InlineData(500, "{}", ExitCodes.ApiError)]
    [InlineData(404, "{}", ExitCodes.NotFound)]
    [InlineData(200, "{bad-json", ExitCodes.ApiError)]
    [InlineData(200, "", ExitCodes.ApiError)]
    [InlineData(200, "{\"id\":99,\"status\":\"Completed\"}", ExitCodes.ApiError)]
    public async Task RunCommand_Wait_InvalidPollResponse_StopsPolling(int status, string body, int expectedExitCode)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":10,\"status\":\"Pending\"}", "/api/projects/4/analyses/10"));
        _responses.Enqueue((status, body, null));

        var cmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", Wait = true }, CancellationToken.None);

        Assert.Equal(expectedExitCode, code);
        Assert.Equal(2, _requests.Count);
    }

    [Fact]
    public async Task RunCommand_Wait_CancelledDuringDelay_ReturnsInterrupted()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":10,\"status\":\"Pending\"}", "/api/projects/4/analyses/10"));

        using var cts = new CancellationTokenSource();
        var cmd = new AnalysesRunCommand(factory, (_, ct) =>
        {
            cts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        });

        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", Wait = true }, cts.Token);

        Assert.Equal(ExitCodes.Interrupted, code);
        Assert.Single(_requests);
    }

    [Theory]
    [InlineData("gateway")]
    [InlineData("gateway/")]
    public async Task RunCommand_Wait_WithPathPrefixBaseUri_NormalizesPostLocationAndPoll(string prefix)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((202, "{\"id\":10,\"status\":\"Pending\"}", $"/{prefix.TrimEnd('/')}/api/projects/4/analyses/10"));
        _responses.Enqueue((200, "{\"id\":10,\"status\":\"Completed\"}", null));

        var cmd = new AnalysesRunCommand(factory, NoDelay);
        var prefixedUrl = $"{_baseUrl}{prefix}";
        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesRunCommandSettings { ApiUrl = prefixedUrl, ProjectId = "4", Wait = true }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        var requests = _requests.ToArray();
        Assert.Equal(2, requests.Length);
        Assert.Equal("POST", requests[0].Method);
        Assert.Equal("/gateway/api/projects/4/analyses", requests[0].Path);
        Assert.Equal("GET", requests[1].Method);
        Assert.Equal("/gateway/api/projects/4/analyses/10", requests[1].Path);
    }

    [Theory]
    [InlineData("table")]
    [InlineData("json")]
    public async Task ListCommand_ReturnsPagedSummaries(string format)
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"items\":[{\"id\":1,\"commitId\":5,\"status\":\"Completed\"}],\"page\":1,\"pageSize\":20,\"totalCount\":1}", null));

        var cmd = new AnalysesListCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesListCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", OutputFormat = format }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("GET", requests[0].Method);
        Assert.Equal("/api/projects/4/analyses", requests[0].Path);
    }

    [Fact]
    public async Task LatestCommand_WithFull_ReturnsAnalysis()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"id\":12,\"commitId\":5,\"status\":\"Completed\",\"results\":[{\"id\":1,\"filePath\":\"Program.cs\",\"lineNumber\":10,\"rule\":\"SEC001\",\"message\":\"Анализ завершён\",\"severity\":\"Warning\",\"recommendation\":\"Fix it\",\"analyzerType\":\"CSharp\"}]}", null));

        var cmd = new AnalysesLatestCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesDetailCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", Full = true, OutputFormat = "table" }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("GET", requests[0].Method);
        Assert.Equal("/api/projects/4/analyses/latest", requests[0].Path);
    }

    [Fact]
    public async Task GetCommand_ValidIds_ReturnsAnalysis()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"id\":15,\"commitId\":5,\"status\":\"Completed\",\"results\":[]}", null));

        var cmd = new AnalysesGetCommand(factory);
        var code = await cmd.ExecuteAsync(CreateContext(), new AnalysesGetCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", AnalysisId = 15, Short = true, OutputFormat = "table" }, CancellationToken.None);

        Assert.Equal(ExitCodes.Success, code);
        var requests = _requests.ToArray();
        Assert.Single(requests);
        Assert.Equal("GET", requests[0].Method);
        Assert.Equal("/api/projects/4/analyses/15", requests[0].Path);
    }

    [Fact]
    public async Task DetailCommands_ShortAndFullTogether_RejectedBeforeHttp()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var runCmd = new AnalysesRunCommand(factory, NoDelay);
        var code = await runCmd.ExecuteAsync(CreateContext(), new AnalysesRunCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", Short = true, Full = true }, CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task DetailCommands_ShortOrFullWithJson_RejectedBeforeHttp()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        var getCmd = new AnalysesGetCommand(factory);
        var code = await getCmd.ExecuteAsync(CreateContext(), new AnalysesGetCommandSettings { ApiUrl = _baseUrl, ProjectId = "4", AnalysisId = 15, Full = true, OutputFormat = "json" }, CancellationToken.None);

        Assert.Equal(ExitCodes.InvalidArguments, code);
        Assert.Empty(_requests);
    }

    [Fact]
    public async Task AnalysesGet_CompletedWithEmptyResults_OutputsNoFindingsDetected()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"id\":15,\"commitId\":5,\"status\":\"Completed\",\"results\":[]}", null));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesGetCommand(factory);
            var settings = new AnalysesGetCommandSettings
            {
                ApiUrl = _baseUrl,
                ProjectId = "4",
                AnalysisId = 15,
                OutputFormat = "table",
                Short = true
            };
            return cmd.ExecuteAsync(CreateContext(), settings, CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("No findings detected.", output.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnalysesGet_PendingWithEmptyResults_DoesNotOutputNoFindingsDetected()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"id\":15,\"commitId\":5,\"status\":\"Pending\",\"results\":[]}", null));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesGetCommand(factory);
            var settings = new AnalysesGetCommandSettings
            {
                ApiUrl = _baseUrl,
                ProjectId = "4",
                AnalysisId = 15,
                OutputFormat = "table",
                Short = true
            };
            return cmd.ExecuteAsync(CreateContext(), settings, CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("Analysis is pending execution.", output.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("No findings detected.", output.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnalysesGet_RunningWithEmptyResults_DoesNotOutputNoFindingsDetected()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"id\":15,\"commitId\":5,\"status\":\"Running\",\"results\":[]}", null));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesGetCommand(factory);
            var settings = new AnalysesGetCommandSettings
            {
                ApiUrl = _baseUrl,
                ProjectId = "4",
                AnalysisId = 15,
                OutputFormat = "table",
                Short = true
            };
            return cmd.ExecuteAsync(CreateContext(), settings, CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("Analysis is currently running.", output.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("No findings detected.", output.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnalysesGet_FailedWithEmptyResults_ShowsFailedStateAndNotNoFindingsDetected()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"id\":15,\"commitId\":5,\"status\":\"Failed\",\"errorMessage\":\"Build failed\",\"results\":[]}", null));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesGetCommand(factory);
            var settings = new AnalysesGetCommandSettings
            {
                ApiUrl = _baseUrl,
                ProjectId = "4",
                AnalysisId = 15,
                OutputFormat = "table",
                Short = true
            };
            return cmd.ExecuteAsync(CreateContext(), settings, CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.Contains("Analysis failed.", output.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("No findings detected.", output.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnalysesGet_CompletedWithResults_Short_OmitsNoFindingsDetected()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"id\":15,\"commitId\":5,\"status\":\"Completed\",\"results\":[{\"id\":1,\"filePath\":\"Program.cs\",\"lineNumber\":10,\"rule\":\"Rule001\",\"message\":\"Unused variable\",\"severity\":\"Warning\",\"recommendation\":\"Remove it\",\"analyzerType\":\"CSharp\"}]}", null));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesGetCommand(factory);
            var settings = new AnalysesGetCommandSettings
            {
                ApiUrl = _baseUrl,
                ProjectId = "4",
                AnalysisId = 15,
                OutputFormat = "table",
                Short = true
            };
            return cmd.ExecuteAsync(CreateContext(), settings, CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.DoesNotContain("No findings detected.", output.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Rule001", output.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnalysesGet_CompletedWithResults_Full_OutputsResults()
    {
        var factory = new CliApiClientFactory(new InMemoryTokenStore("jwt-1"));
        _responses.Enqueue((200, "{\"id\":15,\"commitId\":5,\"status\":\"Completed\",\"results\":[{\"id\":1,\"filePath\":\"Program.cs\",\"lineNumber\":10,\"rule\":\"Rule001\",\"message\":\"Unused variable\",\"severity\":\"Warning\",\"recommendation\":\"Remove it\",\"analyzerType\":\"CSharp\"}]}", null));

        var output = await RunWithCapturedOutAsync(() =>
        {
            var cmd = new AnalysesGetCommand(factory);
            var settings = new AnalysesGetCommandSettings
            {
                ApiUrl = _baseUrl,
                ProjectId = "4",
                AnalysisId = 15,
                OutputFormat = "table",
                Full = true
            };
            return cmd.ExecuteAsync(CreateContext(), settings, CancellationToken.None);
        });

        Assert.Equal(ExitCodes.Success, output.ExitCode);
        Assert.DoesNotContain("No findings detected.", output.Text, StringComparison.Ordinal);
    }

    private static async Task<(int ExitCode, string Text)> RunWithCapturedOutAsync(Func<Task<int>> action)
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

    private static Task NoDelay(TimeSpan _, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    private static CommandContext CreateContext() => new([], new FakeRemainingArguments(), "test", null);

    [Fact]
    public void AnalysisOutput_FullTable_RendersSingleCombinedTableForMultipleResults()
    {
        var originalOut = Console.Out;
        var originalAnsiConsole = Spectre.Console.AnsiConsole.Console;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        Spectre.Console.AnsiConsole.Console = Spectre.Console.AnsiConsole.Create(
            new Spectre.Console.AnsiConsoleSettings { Out = new Spectre.Console.AnsiConsoleOutput(writer) });

        var analysis = new NetScope.Cli.Api.Contracts.AnalysisDto
        {
            Id = 5,
            CommitId = 9,
            Status = NetScope.Cli.Api.Contracts.AnalysisStatus.Completed,
            Results =
            [
                new NetScope.Cli.Api.Contracts.AnalysisResultDto
                {
                    Id = 1,
                    FilePath = "Program.cs",
                    LineNumber = 10,
                    Rule = "CS001",
                    Message = "First issue",
                    Severity = NetScope.Cli.Api.Contracts.Severity.Warning
                },
                new NetScope.Cli.Api.Contracts.AnalysisResultDto
                {
                    Id = 2,
                    FilePath = "Service.cs",
                    LineNumber = 25,
                    Rule = "SEC001",
                    Message = "Second issue",
                    Severity = NetScope.Cli.Api.Contracts.Severity.Error
                }
            ]
        };

        try
        {
            NetScope.Cli.Commands.Analyses.AnalysisOutput.Write("table", analysis, full: true);
            var output = writer.ToString();
            Assert.Contains("Id: 5", output);
            Assert.Contains("Analysis Results (2)", output);
            Assert.Contains("CS001", output);
            Assert.Contains("SEC001", output);
            Assert.DoesNotContain("Result 1 of 2", output);
            Assert.DoesNotContain("Field", output);
            Assert.Contains("SeveritySummary: Critical: 0, Error: 1, Warning: 1, Info: 0", output);
        }
        finally
        {
            Spectre.Console.AnsiConsole.Console = originalAnsiConsole;
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void AnalysisOutput_SeveritySummary_ShowsAllLevelsWithZeros_AndHandlesEmptyAndUnknown()
    {
        var originalOut = Console.Out;
        var originalAnsiConsole = Spectre.Console.AnsiConsole.Console;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        Spectre.Console.AnsiConsole.Console = Spectre.Console.AnsiConsole.Create(
            new Spectre.Console.AnsiConsoleSettings { Out = new Spectre.Console.AnsiConsoleOutput(writer) });

        try
        {
            NetScope.Cli.Commands.Analyses.AnalysisOutput.Write("table", new NetScope.Cli.Api.Contracts.AnalysisDto
            {
                Id = 1,
                CommitId = 1,
                Status = NetScope.Cli.Api.Contracts.AnalysisStatus.Completed,
                Results = []
            });
            Assert.Contains("SeveritySummary: Critical: 0, Error: 0, Warning: 0, Info: 0", writer.ToString());

            writer.GetStringBuilder().Clear();
            NetScope.Cli.Commands.Analyses.AnalysisOutput.Write("table", new NetScope.Cli.Api.Contracts.AnalysisDto
            {
                Id = 2,
                CommitId = 1,
                Status = NetScope.Cli.Api.Contracts.AnalysisStatus.Completed,
                Results =
                [
                    new() { Id = 1, Severity = NetScope.Cli.Api.Contracts.Severity.Critical },
                    new() { Id = 2, Severity = NetScope.Cli.Api.Contracts.Severity.Warning },
                    new() { Id = 3, Severity = (NetScope.Cli.Api.Contracts.Severity)999 }
                ]
            });
            Assert.Contains("SeveritySummary: Critical: 1, Error: 0, Warning: 1, Info: 0, Unknown: 1", writer.ToString());
        }
        finally
        {
            Spectre.Console.AnsiConsole.Console = originalAnsiConsole;
            Console.SetOut(originalOut);
        }
    }

    [Fact]
    public void AnalysisOutput_FullTable_Handles450ResultsWithMarkupCharactersAndLongStrings()
    {
        var originalOut = Console.Out;
        var originalAnsiConsole = Spectre.Console.AnsiConsole.Console;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        Spectre.Console.AnsiConsole.Console = Spectre.Console.AnsiConsole.Create(
            new Spectre.Console.AnsiConsoleSettings { Out = new Spectre.Console.AnsiConsoleOutput(writer) });
        Spectre.Console.AnsiConsole.Console.Profile.Width = 240;

        var results = Enumerable.Range(1, 450)
            .Select(i => new NetScope.Cli.Api.Contracts.AnalysisResultDto
            {
                Id = i,
                FilePath = $"src/Folder/[Module{i}]/File_{i}.cs",
                LineNumber = i * 2,
                Rule = $"R{i:D3}",
                Message = $"Issue #{i} in [dbo].[Users] with [Authorize] tag: " + new string('a', 40),
                Severity = i % 2 == 0 ? NetScope.Cli.Api.Contracts.Severity.Warning : NetScope.Cli.Api.Contracts.Severity.Critical,
                Recommendation = $"Fix [item {i}]",
                AnalyzerType = NetScope.Cli.Api.Contracts.AnalyzerType.CSharp
            })
            .ToList();

        try
        {
            NetScope.Cli.Commands.Analyses.AnalysisOutput.Write("table", new NetScope.Cli.Api.Contracts.AnalysisDto
            {
                Id = 11,
                CommitId = 156,
                Status = NetScope.Cli.Api.Contracts.AnalysisStatus.Completed,
                Results = results
            }, full: true);

            var output = writer.ToString();
            Assert.Contains("Analysis Results (450)", output);
            Assert.Contains("R001", output);
            Assert.Contains("R450", output);
            Assert.Contains("[dbo].[Users]", output);
        }
        finally
        {
            Spectre.Console.AnsiConsole.Console = originalAnsiConsole;
            Console.SetOut(originalOut);
        }
    }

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
