using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NetScope.Bot.Api;
using NetScope.Bot.Api.Contracts;
using NetScope.Bot.Commands;

namespace NetScope.Bot.Tests;

public sealed class BotInteractiveNavigationTests
{
    [Fact]
    public async Task HandleCommandAsync_StartWithoutToken_HidesRawApiPathAndIncludesButtons()
    {
        var backendMock = new Mock<INetScopeBackendClient>();
        var handler = new BotCommandHandler(backendMock.Object, NullLogger<BotCommandHandler>.Instance);

        var response = await handler.HandleCommandAsync(101, 202, "tester", "/start");

        Assert.DoesNotContain("POST /api/auth/me/bot/link-token", response.Text, StringComparison.Ordinal);
        Assert.Contains("NetScope Desktop", response.Text, StringComparison.Ordinal);
        Assert.Contains("netscope bot link", response.Text, StringComparison.Ordinal);
        Assert.NotNull(response.ReplyMarkup);

        var callbacks = response.ReplyMarkup!.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData).ToList();
        Assert.Contains("projs:1", callbacks);
        Assert.Contains("help", callbacks);
    }

    [Fact]
    public async Task HandleCallbackAsync_NavigationFlow_MenuProjectsProjectAnalysesAnalysisLatestRun()
    {
        var backendMock = new Mock<INetScopeBackendClient>();

        backendMock.Setup(c => c.GetProjectsAsync(101, 1, 6, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<ProjectDtoPagedResultDto>.Success(new ProjectDtoPagedResultDto
            {
                Page = 1,
                TotalCount = 8,
                Items =
                [
                    new ProjectDto { Id = 7, Name = "NetScope", RepoUrl = "https://github.com/org/netscope" }
                ]
            }));

        backendMock.Setup(c => c.GetProjectAsync(101, "7", It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<ProjectDto>.Success(new ProjectDto
            {
                Id = 7,
                Name = "NetScope",
                RepoUrl = "https://github.com/org/netscope"
            }));

        backendMock.Setup(c => c.GetProjectAnalysesAsync(101, "7", 1, 6, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisSummaryDtoPagedResultDto>.Success(new AnalysisSummaryDtoPagedResultDto
            {
                Page = 1,
                TotalCount = 1,
                Items =
                [
                    new AnalysisSummaryDto
                    {
                        Id = 42,
                        CommitId = 9,
                        CommitHash = "abcdef123456",
                        Status = AnalysisStatus.Completed,
                        CreatedAt = DateTimeOffset.UtcNow
                    }
                ]
            }));

        var completedAnalysis = new AnalysisDto
        {
            Id = 42,
            CommitId = 9,
            Status = AnalysisStatus.Completed,
            Results = [new AnalysisResultDto { Severity = Severity.Error, Rule = "SEC001", FilePath = "Program.cs", LineNumber = 10 }]
        };

        backendMock.Setup(c => c.GetProjectAnalysisByIdAsync(101, "7", 42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisDto>.Success(completedAnalysis));

        backendMock.Setup(c => c.GetLatestProjectAnalysisAsync(101, "7", It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisDto>.Success(completedAnalysis));

        backendMock.Setup(c => c.StartProjectAnalysisAsync(101, "7", It.IsAny<CreateProjectAnalysisDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisDto>.Success(new AnalysisDto
            {
                Id = 99,
                CommitId = 10,
                Status = AnalysisStatus.Pending
            }));

        var handler = new BotCommandHandler(backendMock.Object, NullLogger<BotCommandHandler>.Instance);

        var menu = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.Menu());
        Assert.Contains("projs:1", menu.ReplyMarkup!.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData));

        var projs = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.Projects(1));
        var projButtons = projs.ReplyMarkup!.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData).ToList();
        Assert.Contains("proj:7", projButtons);
        Assert.Contains("projs:2", projButtons);

        var proj = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.Project(7));
        var projCardButtons = proj.ReplyMarkup!.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData).ToList();
        Assert.Contains("run:7", projCardButtons);
        Assert.Contains("latest:7", projCardButtons);
        Assert.Contains("anls:7:1", projCardButtons);

        var anls = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.Analyses(7, 1));
        Assert.Contains("anl:7:42", anls.ReplyMarkup!.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData));

        var anl = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.Analysis(7, 42));
        Assert.Contains("Error: 1", anl.Text);

        var latest = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.Latest(7));
        Assert.Contains("#42", latest.Text);

        var run = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.RunAnalysis(7));
        Assert.Equal("Анализ поставлен в очередь", run.CallbackToast);
        Assert.Contains("anl:7:99", run.ReplyMarkup!.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData));
    }

    [Fact]
    public async Task HandleCallbackAsync_UnlinkFlowAndUnknownCallback_WorkCorrectly()
    {
        var backendMock = new Mock<INetScopeBackendClient>();
        backendMock.Setup(c => c.UnlinkAccountAsync(101, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult.Success());

        var handler = new BotCommandHandler(backendMock.Object, NullLogger<BotCommandHandler>.Instance);

        var ask = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.UnlinkAsk());
        var askButtons = ask.ReplyMarkup!.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData).ToList();
        Assert.Contains("unlink:yes", askButtons);
        Assert.Contains("unlink:no", askButtons);

        var cancel = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.UnlinkCancel());
        Assert.Equal("Отвязка отменена", cancel.CallbackToast);
        backendMock.Verify(c => c.UnlinkAccountAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);

        var confirm = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.UnlinkConfirm());
        Assert.Equal("Аккаунт отвязан", confirm.CallbackToast);
        backendMock.Verify(c => c.UnlinkAccountAsync(101, It.IsAny<CancellationToken>()), Times.Once);

        var unknown = await handler.HandleCallbackAsync(101, 202, "tester", "bad:callback");
        Assert.Equal("Действие устарело", unknown.CallbackToast);
    }

    [Fact]
    public async Task HandleCallbackAsync_DashboardNotificationsSyncFindingsAndExport_WorkEndToEnd()
    {
        var backendMock = new Mock<INetScopeBackendClient>();

        backendMock.Setup(c => c.GetAccountStatusAsync(101, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<BotAccountStatusDto>.Success(new BotAccountStatusDto
            {
                IsLinked = true,
                IsNotificationsEnabled = true
            }));

        backendMock.Setup(c => c.UpdateNotificationsAsync(101, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<BotAccountStatusDto>.Success(new BotAccountStatusDto
            {
                IsLinked = true,
                IsNotificationsEnabled = false
            }));

        backendMock.Setup(c => c.GetDashboardOverviewAsync(101, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<DashboardOverviewDto>.Success(new DashboardOverviewDto
            {
                Summary = new DashboardSummaryDto
                {
                    ProjectsCount = 2,
                    AnalysesCount = 5,
                    ActiveAnalysesCount = 1,
                    TotalFindingsCount = 7,
                    CriticalCount = 1,
                    ErrorCount = 2,
                    WarningCount = 3,
                    InfoCount = 1
                },
                RecentProjects =
                [
                    new DashboardProjectItemDto { Id = 7, Name = "NetScope" }
                ]
            }));

        backendMock.Setup(c => c.SyncProjectAsync(101, "7", It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<GitHubSyncResultDto>.Success(new GitHubSyncResultDto
            {
                Added = 4,
                Skipped = 1,
                AlreadyCurrent = false
            }));

        var results = Enumerable.Range(1, 7)
            .Select(i => new AnalysisResultDto
            {
                Id = 100 + i,
                Rule = i == 1 ? "SEC001" : $"CSHARP00{i}",
                DiagnosticCode = i == 1 ? null : "CS0168",
                AnalyzerType = i == 1 ? AnalyzerType.Security : AnalyzerType.CSharp,
                Severity = i == 1 ? Severity.Critical : Severity.Warning,
                FilePath = $"src/File{i}.cs",
                LineNumber = i * 10,
                ColumnNumber = 3,
                Message = $"Сообщение #{i}",
                Recommendation = $"Рекомендация #{i}"
            })
            .ToList();

        backendMock.Setup(c => c.GetProjectAnalysisByIdAsync(101, "7", 42, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisDto>.Success(new AnalysisDto
            {
                Id = 42,
                CommitId = 9,
                Status = AnalysisStatus.Completed,
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-2),
                CompletedAt = DateTimeOffset.UtcNow,
                Results = results
            }));

        var handler = new BotCommandHandler(backendMock.Object, NullLogger<BotCommandHandler>.Instance);

        var menu = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.Menu());
        var menuCallbacks = menu.ReplyMarkup!.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData).ToList();
        Assert.Contains("dash", menuCallbacks);
        Assert.Contains("notif:off", menuCallbacks);

        var toggled = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.NotificationsOff());
        Assert.Equal("Уведомления отключены", toggled.CallbackToast);
        Assert.Contains("notif:on", toggled.ReplyMarkup!.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData));

        var dash = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.Dashboard());
        Assert.Contains("Проектов: 2", dash.Text);
        Assert.Contains("proj:7", dash.ReplyMarkup!.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData));

        var sync = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.SyncProject(7));
        Assert.Equal("Синхронизация завершена", sync.CallbackToast);
        Assert.Contains("Добавлено коммитов: 4", sync.Text);

        var findingsPage1 = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.Findings(7, 42, "a", 1));
        var fndCallbacks = findingsPage1.ReplyMarkup!.InlineKeyboard.SelectMany(r => r).Select(b => b.CallbackData).ToList();
        Assert.Contains("fnd:7:42:a:2", fndCallbacks);
        Assert.Contains("fndd:7:42:101", fndCallbacks);

        var criticalOnly = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.Findings(7, 42, "c", 1));
        Assert.Contains("Найдено: 1", criticalOnly.Text);
        Assert.Contains("SEC001", criticalOnly.Text);

        var detail = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.FindingDetail(7, 42, 101));
        Assert.Contains("Сообщение #1", detail.Text);
        Assert.Contains("Рекомендация #1", detail.Text);

        var exportMd = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.ExportMarkdown(7, 42));
        Assert.False(exportMd.EditExistingMessage);
        Assert.NotNull(exportMd.Document);
        Assert.EndsWith(".md", exportMd.Document!.FileName);
        var mdText = Encoding.UTF8.GetString(exportMd.Document.Content);
        Assert.Contains("# Отчёт анализа NetScope #42", mdText);
        Assert.Contains("SEC001", mdText);

        var exportJson = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.ExportJson(7, 42));
        Assert.False(exportJson.EditExistingMessage);
        Assert.NotNull(exportJson.Document);
        Assert.EndsWith(".json", exportJson.Document!.FileName);
        using var jsonDoc = JsonDocument.Parse(exportJson.Document.Content);
        Assert.Equal(42, jsonDoc.RootElement.GetProperty("meta").GetProperty("analysisId").GetInt32());
        Assert.Equal(7, jsonDoc.RootElement.GetProperty("findings").GetArrayLength());
    }

    [Fact]
    public async Task CompareCallback_Command_Exports_AndErrors_WorkProperly()
    {
        var dto = new AnalysisComparisonDto
        {
            BaseAnalysis = new AnalysisComparisonEndpointDto { Id = 10, CommitHash = "aaaa1111bbbb2222", FindingsCount = 1 },
            TargetAnalysis = new AnalysisComparisonEndpointDto { Id = 42, CommitHash = "cccc3333dddd4444", FindingsCount = 2 },
            Summary = new AnalysisComparisonSummaryDto
            {
                BaseTotalCount = 1,
                TargetTotalCount = 2,
                AddedCount = 1,
                ResolvedCount = 0,
                UnchangedCount = 1,
                NetDelta = 1,
                AddedBySeverity = new SeverityCountsDto { Critical = 1 },
                ResolvedBySeverity = new SeverityCountsDto(),
                UnchangedBySeverity = new SeverityCountsDto { Warning = 1 }
            },
            Added =
            [
                new AnalysisResultDto { Id = 100, Rule = "SQL001", FilePath = "src/Db.cs", LineNumber = 12, Severity = Severity.Critical, Message = "Unsafe SQL" }
            ],
            Resolved = [],
            Unchanged = []
        };

        var backendMock = new Mock<INetScopeBackendClient>();
        backendMock.Setup(x => x.CompareProjectAnalysesAsync(101, "7", null, 42, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisComparisonDto>.Success(dto));
        backendMock.Setup(x => x.CompareProjectAnalysesAsync(101, "7", 10, 42, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisComparisonDto>.Success(dto));

        var handler = new BotCommandHandler(backendMock.Object, NullLogger<BotCommandHandler>.Instance);

        var cmpResp = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.Compare(7, 42));
        Assert.Contains("Сравнение анализов", cmpResp.Text);
        Assert.Contains("SQL001", cmpResp.Text);

        var cmdResp = await handler.HandleCommandAsync(101, 202, "tester", "/compare 7 10 42");
        Assert.Contains("+Новых: 1", cmdResp.Text);

        var mdResp = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.CompareExportMarkdown(7, 42));
        Assert.NotNull(mdResp.Document);
        Assert.EndsWith(".md", mdResp.Document!.FileName);
        Assert.Contains("SQL001", Encoding.UTF8.GetString(mdResp.Document.Content));

        var jsonResp = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.CompareExportJson(7, 42));
        Assert.NotNull(jsonResp.Document);
        Assert.EndsWith(".json", jsonResp.Document!.FileName);

        backendMock.Setup(x => x.CompareProjectAnalysesAsync(101, "7", null, 99, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisComparisonDto>.Failure(new BackendApiError(HttpStatusCode.Conflict, "ANALYSIS_NOT_COMPLETED", "Not completed")));
        var conflictResp = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.Compare(7, 99));
        Assert.Contains("ещё не завершены", conflictResp.Text);

        backendMock.Setup(x => x.CompareProjectAnalysesAsync(101, "7", null, 100, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(BackendApiResult<AnalysisComparisonDto>.Failure(new BackendApiError(HttpStatusCode.NotFound, "ANALYSIS_NOT_FOUND", "Not found")));
        var notFoundResp = await handler.HandleCallbackAsync(101, 202, "tester", BotCallbackData.Compare(7, 100));
        Assert.Contains("не найдены", notFoundResp.Text);
    }
}
