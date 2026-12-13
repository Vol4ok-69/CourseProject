using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NetScope.Bot.Api;
using NetScope.Bot.Api.Contracts;
using NetScope.Bot.Commands;

namespace NetScope.Bot.Tests;

public sealed class BotCommandHandlerTests
{
    [Theory]
    [InlineData("/start", "/start", new string[0])]
    [InlineData("/start@NetScopeBot abc123", "/start", new[] { "abc123" })]
    [InlineData("  /ANALYZE  MyProject  deadbeef  ", "/analyze", new[] { "MyProject", "deadbeef" })]
    [InlineData("/analyze \"My Project\" deadbeef", "/analyze", new[] { "My Project", "deadbeef" })]
    public void ParsedBotCommand_ParsesValidCommandsAndArgs(string input, string expectedName, string[] expectedArgs)
    {
        var parsed = ParsedBotCommand.TryParse(input);
        Assert.NotNull(parsed);
        Assert.Equal(expectedName, parsed.Name);
        Assert.Equal(expectedArgs, parsed.Args);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hello world")]
    [InlineData("/")]
    public void ParsedBotCommand_ReturnsNullForNonCommands(string? input)
    {
        Assert.Null(ParsedBotCommand.TryParse(input));
    }

    [Fact]
    public async Task HandleAsync_StartWithoutToken_ReturnsWelcomeMessage()
    {
        var backendMock = new Mock<INetScopeBackendClient>();
        var handler = new BotCommandHandler(backendMock.Object, NullLogger<BotCommandHandler>.Instance);

        var reply = await handler.HandleAsync(101, 202, "tester", "/start");

        Assert.Contains("Добро пожаловать", reply, StringComparison.Ordinal);
        Assert.Contains("/help", reply, StringComparison.Ordinal);
        backendMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task HandleAsync_StartWithToken_CallsBackendAndReturnsSuccessOrFriendlyError()
    {
        var backendMock = new Mock<INetScopeBackendClient>();
        backendMock.Setup(c => c.RedeemLinkTokenAsync(
                It.Is<RedeemBotLinkTokenDto>(r => r.Token == "one-time-tok" && r.BotUserId == 101 && r.BotChatId == 202 && r.BotUsername == "tester"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<BotAccountStatusDto>.Success(new BotAccountStatusDto { IsLinked = true, IsNotificationsEnabled = true }));

        var handler = new BotCommandHandler(backendMock.Object, NullLogger<BotCommandHandler>.Instance);

        var okReply = await handler.HandleAsync(101, 202, "tester", "/start one-time-tok");
        Assert.Contains("успешно привязан", okReply, StringComparison.OrdinalIgnoreCase);

        backendMock.Setup(c => c.RedeemLinkTokenAsync(
                It.Is<RedeemBotLinkTokenDto>(r => r.Token == "expired-tok"),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<BotAccountStatusDto>.Failure(
                new BackendApiError(HttpStatusCode.Conflict, "BOT_LINK_TOKEN_EXPIRED", "Expired")));

        var expiredReply = await handler.HandleAsync(101, 202, "tester", "/start expired-tok");
        Assert.Contains("истёк", expiredReply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task HandleAsync_ProjectsAnalyzeLatestAndMissingLink_ReturnExpectedResponses()
    {
        var backendMock = new Mock<INetScopeBackendClient>();

        backendMock.Setup(c => c.GetProjectsAsync(101, 1, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<ProjectDtoPagedResultDto>.Success(new ProjectDtoPagedResultDto
            {
                Page = 1,
                TotalCount = 1,
                Items = [new ProjectDto { Id = 7, Name = "NetScope", RepoUrl = "https://github.com/org/netscope" }]
            }));

        backendMock.Setup(c => c.StartProjectAnalysisAsync(101, "NetScope", It.Is<CreateProjectAnalysisDto>(d => d.CommitHash == "abc1234"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisDto>.Success(new AnalysisDto { Id = 55, CommitId = 12, Status = AnalysisStatus.Pending }));

        backendMock.Setup(c => c.UnlinkAccountAsync(101, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult.Success());

        backendMock.Setup(c => c.GetLatestProjectAnalysisAsync(101, "NetScope", It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisDto>.Success(new AnalysisDto
            {
                Id = 55,
                CommitId = 12,
                Status = AnalysisStatus.Completed,
                Results =
                [
                    new AnalysisResultDto { Severity = Severity.Critical },
                    new AnalysisResultDto { Severity = Severity.Warning }
                ]
            }));

        backendMock.Setup(c => c.GetProjectAsync(999, "SecretProject", It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<ProjectDto>.Failure(
                new BackendApiError(HttpStatusCode.NotFound, "BOT_ACCOUNT_NOT_FOUND", "Not linked")));

        var handler = new BotCommandHandler(backendMock.Object, NullLogger<BotCommandHandler>.Instance);

        var projectsReply = await handler.HandleAsync(101, 202, "tester", "/projects");
        Assert.Contains("NetScope", projectsReply, StringComparison.Ordinal);
        Assert.Contains("[ID 7]", projectsReply, StringComparison.Ordinal);

        var analyzeReply = await handler.HandleAsync(101, 202, "tester", "/analyze NetScope abc1234");
        Assert.Contains("#55", analyzeReply, StringComparison.Ordinal);
        Assert.Contains("очередь", analyzeReply, StringComparison.OrdinalIgnoreCase);

        var latestReply = await handler.HandleAsync(101, 202, "tester", "/latest NetScope");
        Assert.Contains("Замечаний: 2", latestReply, StringComparison.Ordinal);
        Assert.Contains("Critical: 1", latestReply, StringComparison.Ordinal);

        var statusReply = await handler.HandleAsync(101, 202, "tester", "/status NetScope");
        Assert.Contains("Completed", statusReply, StringComparison.Ordinal);

        var unlinkReply = await handler.HandleAsync(101, 202, "tester", "/unlink");
        Assert.Contains("отвязан", unlinkReply, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("отменены", unlinkReply, StringComparison.OrdinalIgnoreCase);

        var unlinkedReply = await handler.HandleAsync(999, 202, "stranger", "/project SecretProject");
        Assert.Contains("не привязан", unlinkedReply, StringComparison.OrdinalIgnoreCase);

        var unknownReply = await handler.HandleAsync(101, 202, "tester", "/unknowncmd");
        Assert.Contains("Неизвестная команда", unknownReply, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HandleAsync_UnlinkNotFound_ReturnsNotLinkedMessage()
    {
        var backendMock = new Mock<INetScopeBackendClient>();
        backendMock.Setup(c => c.UnlinkAccountAsync(555, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult.Failure(
                new BackendApiError(HttpStatusCode.NotFound, "BOT_ACCOUNT_NOT_FOUND", "Not linked")));

        var handler = new BotCommandHandler(backendMock.Object, NullLogger<BotCommandHandler>.Instance);

        var reply = await handler.HandleAsync(555, 202, "tester", "/unlink");
        Assert.Contains("не привязан", reply, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task HandleAsync_AnalysisById_DisplaysFindingsAndValidatesArgs()
    {
        var backendMock = new Mock<INetScopeBackendClient>();
        var findings = Enumerable.Range(1, 7)
            .Select(i => new AnalysisResultDto
            {
                Severity = i == 1 ? Severity.Critical : Severity.Warning,
                Rule = $"RULE-{i}",
                FilePath = $"src/File{i}.cs",
                LineNumber = i * 10
            })
            .ToList();

        backendMock.Setup(c => c.GetProjectAnalysisByIdAsync(101, "My Cool Project", 77, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisDto>.Success(new AnalysisDto
            {
                Id = 77,
                CommitId = 12,
                Status = AnalysisStatus.Completed,
                Results = findings
            }));

        var handler = new BotCommandHandler(backendMock.Object, NullLogger<BotCommandHandler>.Instance);

        var invalidReply = await handler.HandleAsync(101, 202, "tester", "/analysis OnlyOneArg");
        Assert.Contains("Использование: /analysis", invalidReply, StringComparison.Ordinal);

        var reply = await handler.HandleAsync(101, 202, "tester", "/analysis My Cool Project 77");
        Assert.Contains("#77", reply, StringComparison.Ordinal);
        Assert.Contains("Замечаний: 7", reply, StringComparison.Ordinal);
        Assert.Contains("[Critical] RULE-1 — src/File1.cs:10", reply, StringComparison.Ordinal);
        Assert.Contains("RULE-5", reply, StringComparison.Ordinal);
        Assert.DoesNotContain("RULE-6", reply, StringComparison.Ordinal);
        Assert.Contains("и ещё 2", reply, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HandleAsync_SpacesInProjectNameAndErrorCodes_WorkCorrectly()
    {
        var backendMock = new Mock<INetScopeBackendClient>();
        backendMock.Setup(c => c.GetProjectAnalysesAsync(101, "My App", 2, 10, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisSummaryDtoPagedResultDto>.Success(new AnalysisSummaryDtoPagedResultDto
            {
                Page = 2,
                TotalCount = 15,
                Items = [new AnalysisSummaryDto { Id = 1, Status = AnalysisStatus.Completed, CommitHash = "deadbeef1234" }]
            }));

        backendMock.Setup(c => c.StartProjectAnalysisAsync(101, "My App", It.Is<CreateProjectAnalysisDto>(d => d.CommitHash == "deadbeef"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisDto>.Failure(
                new BackendApiError(HttpStatusCode.Conflict, "COMMIT_HASH_AMBIGUOUS", "Ambiguous")));

        backendMock.Setup(c => c.StartProjectAnalysisAsync(101, "My App Two", It.Is<CreateProjectAnalysisDto>(d => d.CommitHash == null), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisDto>.Failure(
                new BackendApiError(HttpStatusCode.BadRequest, "VALIDATION_FAILED", "Некорректный селектор проекта.")));

        var handler = new BotCommandHandler(backendMock.Object, NullLogger<BotCommandHandler>.Instance);

        var analysesReply = await handler.HandleAsync(101, 202, "tester", "/analyses My App 2");
        Assert.Contains("My App", analysesReply, StringComparison.Ordinal);
        Assert.Contains("страница 2", analysesReply, StringComparison.OrdinalIgnoreCase);

        var ambiguousReply = await handler.HandleAsync(101, 202, "tester", "/analyze My App deadbeef");
        Assert.Contains("несколько коммитов", ambiguousReply, StringComparison.OrdinalIgnoreCase);

        var validationReply = await handler.HandleAsync(101, 202, "tester", "/analyze My App Two");
        Assert.Contains("Некорректный селектор проекта", validationReply, StringComparison.Ordinal);
    }
}
