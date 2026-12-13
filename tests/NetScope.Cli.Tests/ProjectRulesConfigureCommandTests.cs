using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using NetScope.Cli.Api.Contracts;
using NetScope.Cli.Api.Http;
using NetScope.Cli.Commands.Projects.Rules;
using NetScope.Cli.Common;
using NetScope.Cli.Security;
using Spectre.Console.Cli;
using Xunit;

namespace NetScope.Cli.Tests;

[Collection("ConsoleTests")]
public sealed class ProjectRulesConfigureCommandTests : IDisposable
{
    private readonly HttpListener _listener;
    private readonly string _baseUrl;
    private readonly CancellationTokenSource _serverCts = new();
    private readonly Task _serverTask;
    private readonly Queue<(int StatusCode, string Body)> _responses = new();
    private readonly List<(string Method, string Path, string Body)> _requests = [];

    public ProjectRulesConfigureCommandTests()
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

                _requests.Add((ctx.Request.HttpMethod, ctx.Request.Url?.AbsolutePath ?? string.Empty, body));

                var (statusCode, responseBody) = _responses.Count > 0
                    ? _responses.Dequeue()
                    : (200, "{}");

                ctx.Response.StatusCode = statusCode;
                ctx.Response.ContentType = "application/json";
                var bytes = Encoding.UTF8.GetBytes(responseBody);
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

    [Fact]
    public async Task ConfigureCommand_RejectsConflictingOrMissingOptions()
    {
        var cmd = new ProjectRulesConfigureCommand(new CliApiClientFactory(new InMemoryTokenStore("jwt")));

        var noOptions = await cmd.ExecuteAsync(
            CreateContext(),
            new ProjectRulesConfigureCommandSettings { ApiUrl = _baseUrl, ProjectId = "1", RuleId = 1 },
            CancellationToken.None);
        Assert.Equal(ExitCodes.InvalidArguments, noOptions);

        var bothSeverity = await cmd.ExecuteAsync(
            CreateContext(),
            new ProjectRulesConfigureCommandSettings
            {
                ApiUrl = _baseUrl,
                ProjectId = "1",
                RuleId = 1,
                Severity = "Error",
                ResetSeverity = true
            },
            CancellationToken.None);
        Assert.Equal(ExitCodes.InvalidArguments, bothSeverity);

        var bothConfig = await cmd.ExecuteAsync(
            CreateContext(),
            new ProjectRulesConfigureCommandSettings
            {
                ApiUrl = _baseUrl,
                ProjectId = "1",
                RuleId = 1,
                ConfigJson = """{"maxLines":1000}""",
                ResetConfig = true
            },
            CancellationToken.None);
        Assert.Equal(ExitCodes.InvalidArguments, bothConfig);

        var badJson = await cmd.ExecuteAsync(
            CreateContext(),
            new ProjectRulesConfigureCommandSettings
            {
                ApiUrl = _baseUrl,
                ProjectId = "1",
                RuleId = 1,
                ConfigJson = "[1,2,3]"
            },
            CancellationToken.None);
        Assert.Equal(ExitCodes.InvalidArguments, badJson);

        Assert.Empty(_requests);
    }

    [Fact]
    public async Task ConfigureCommand_PreservesIsEnabledViaGetAndSendsPutWithSeverityAndConfig()
    {
        var currentRuleJson = """
        {
          "id": 1,
          "code": "CSHARP001",
          "name": "Large Class",
          "analyzerType": "CSharp",
          "defaultSeverity": "Warning",
          "effectiveSeverity": "Warning",
          "isActive": true,
          "isEnabled": false
        }
        """;

        var updatedRuleJson = """
        {
          "id": 1,
          "code": "CSHARP001",
          "name": "Large Class",
          "analyzerType": "CSharp",
          "defaultSeverity": "Warning",
          "severityOverride": "Error",
          "effectiveSeverity": "Error",
          "configuration": { "maxLines": 1200 },
          "effectiveConfiguration": { "maxLines": 1200, "ignoreBlankAndComments": true, "ignoreGeneratedFiles": true },
          "isActive": true,
          "isEnabled": false
        }
        """;

        _responses.Enqueue((200, currentRuleJson));
        _responses.Enqueue((200, updatedRuleJson));

        var cmd = new ProjectRulesConfigureCommand(new CliApiClientFactory(new InMemoryTokenStore("jwt")));
        var exitCode = await cmd.ExecuteAsync(
            CreateContext(),
            new ProjectRulesConfigureCommandSettings
            {
                ApiUrl = _baseUrl,
                ProjectId = "10",
                RuleId = 1,
                Severity = "Error",
                ConfigJson = """{"maxLines":1200}""",
                OutputFormat = "json"
            },
            CancellationToken.None);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(2, _requests.Count);
        Assert.Equal("GET", _requests[0].Method);
        Assert.Equal("/api/projects/10/rules/1", _requests[0].Path);
        Assert.Equal("PUT", _requests[1].Method);
        Assert.Equal("/api/projects/10/rules/1", _requests[1].Path);

        using var putDoc = JsonDocument.Parse(_requests[1].Body);
        Assert.False(putDoc.RootElement.GetProperty("isEnabled").GetBoolean());
        Assert.Equal("Error", putDoc.RootElement.GetProperty("severityOverride").GetString());
        Assert.Equal(1200, putDoc.RootElement.GetProperty("configuration").GetProperty("maxLines").GetInt32());
    }

    [Fact]
    public async Task ConfigureCommand_HandlesResetFlagsAndValidationError()
    {
        _responses.Enqueue((400, """
        {
          "title": "Ошибка валидации",
          "status": 400,
          "detail": "Некорректные параметры.",
          "code": "VALIDATION_FAILED"
        }
        """));

        var cmd = new ProjectRulesConfigureCommand(new CliApiClientFactory(new InMemoryTokenStore("jwt")));
        var exitCode = await cmd.ExecuteAsync(
            CreateContext(),
            new ProjectRulesConfigureCommandSettings
            {
                ApiUrl = _baseUrl,
                ProjectId = "10",
                RuleId = 1,
                Enabled = true,
                ResetSeverity = true,
                ResetConfig = true
            },
            CancellationToken.None);

        Assert.Equal(ExitCodes.ApiError, exitCode);
        Assert.Single(_requests);
        Assert.Equal("PUT", _requests[0].Method);

        using var putDoc = JsonDocument.Parse(_requests[0].Body);
        Assert.True(putDoc.RootElement.GetProperty("isEnabled").GetBoolean());
        Assert.True(putDoc.RootElement.GetProperty("resetSeverityOverride").GetBoolean());
        Assert.True(putDoc.RootElement.GetProperty("resetConfiguration").GetBoolean());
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
