using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using NetScope.Backend.Api.Authentication;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace NetScope.Backend.Tests.Integration;

public sealed class BotIntegrationControllerIntegrationTests : IClassFixture<ApiWebApplicationFactory>
{
    private const string ConfiguredBotApiKey = "stage4-integration-test-bot-key-32chars!";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ApiWebApplicationFactory _factory;

    public BotIntegrationControllerIntegrationTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task BotIntegrationEndpoints_RejectMissingOrInvalidApiKey_Jwt_AndInvalidBotUserIdHeader()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(BotApiKeyAuthenticationDefaults.ConfigurationKeyPath, ConfiguredBotApiKey);
        });

        using var anonymousClient = configuredFactory.CreateClient();
        var (_, userJwt) = await RegisterAndAuthenticateAsync(anonymousClient, "bot_auth_probe_user");

        // 1. Запрос без X-NetScope-Bot-Key -> 401
        var noKeyResponse = await anonymousClient.GetAsync("/api/integrations/bot/projects");
        Assert.Equal(HttpStatusCode.Unauthorized, noKeyResponse.StatusCode);

        // 2. Запрос с неправильным ключом -> 401
        using (var wrongKeyReq = new HttpRequestMessage(HttpMethod.Get, "/api/integrations/bot/projects"))
        {
            wrongKeyReq.Headers.Add(BotApiKeyAuthenticationDefaults.HeaderName, "wrong-bot-key");
            wrongKeyReq.Headers.Add(BotApiKeyAuthenticationDefaults.BotUserIdHeaderName, "1001");
            var wrongKeyResp = await anonymousClient.SendAsync(wrongKeyReq);
            Assert.Equal(HttpStatusCode.Unauthorized, wrongKeyResp.StatusCode);
        }

        // 3. Пользовательский JWT вместо Bot API key -> 401
        using (var jwtReq = new HttpRequestMessage(HttpMethod.Get, "/api/integrations/bot/projects"))
        {
            jwtReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", userJwt);
            jwtReq.Headers.Add(BotApiKeyAuthenticationDefaults.BotUserIdHeaderName, "1001");
            var jwtResp = await anonymousClient.SendAsync(jwtReq);
            Assert.Equal(HttpStatusCode.Unauthorized, jwtResp.StatusCode);
        }

        using var botClient = CreateBotClient(configuredFactory);

        // 4. Корректный ключ без X-NetScope-Bot-User-Id -> 400 VALIDATION_FAILED
        var missingHeaderResp = await botClient.GetAsync("/api/integrations/bot/projects");
        Assert.Equal(HttpStatusCode.BadRequest, missingHeaderResp.StatusCode);
        var missingProblem = await missingHeaderResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.NotNull(missingProblem);
        Assert.Equal("VALIDATION_FAILED", missingProblem.Extensions["code"]?.ToString());

        // 5. Некорректные значения X-NetScope-Bot-User-Id -> 400 VALIDATION_FAILED
        foreach (var invalidHeader in new[] { "0", "-5", "abc", " " })
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "/api/integrations/bot/projects");
            req.Headers.Add(BotApiKeyAuthenticationDefaults.BotUserIdHeaderName, invalidHeader);
            var resp = await botClient.SendAsync(req);
            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            var problem = await resp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
            Assert.NotNull(problem);
            Assert.Equal("VALIDATION_FAILED", problem.Extensions["code"]?.ToString());
        }

        // 6. Непривязанный BotUserId -> 404 BOT_ACCOUNT_NOT_FOUND
        using (var unlinkedReq = new HttpRequestMessage(HttpMethod.Get, "/api/integrations/bot/projects"))
        {
            unlinkedReq.Headers.Add(BotApiKeyAuthenticationDefaults.BotUserIdHeaderName, "999999");
            var unlinkedResp = await botClient.SendAsync(unlinkedReq);
            Assert.Equal(HttpStatusCode.NotFound, unlinkedResp.StatusCode);
            var problem = await unlinkedResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
            Assert.NotNull(problem);
            Assert.Equal("BOT_ACCOUNT_NOT_FOUND", problem.Extensions["code"]?.ToString());
        }
    }

    [Fact]
    public async Task BotIntegrationEndpoints_ProjectsAnalysesAndEnqueueFlow_WorkEndToEnd()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(BotApiKeyAuthenticationDefaults.ConfigurationKeyPath, ConfiguredBotApiKey);
        });

        using var client = configuredFactory.CreateClient();
        var (userId, _) = await RegisterAndAuthenticateAsync(client, "bot_flow_user");
        const long botUserId = 550001L;
        await LinkBotAccountAsync(configuredFactory, userId, botUserId, 660001L, "bot_flow_tg");

        int emptyProjectId;
        int projectWithCommitsId;
        int commit1Id;
        int commit2Id;
        const string commit2Hash = "2222222222222222222222222222222222222222";

        using (var scope = configuredFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var emptyProject = new Project
            {
                Name = "EmptyBotProject",
                RepoUrl = "https://github.com/test/empty-bot-project",
                OwnerId = userId
            };
            var activeProject = new Project
            {
                Name = "ActiveBotProject",
                RepoUrl = "https://github.com/test/active-bot-project",
                OwnerId = userId
            };
            db.Projects.AddRange(emptyProject, activeProject);
            await db.SaveChangesAsync();

            emptyProjectId = emptyProject.Id;
            projectWithCommitsId = activeProject.Id;

            var c1 = new Commit
            {
                ProjectId = projectWithCommitsId,
                CommitHash = "1111111111111111111111111111111111111111",
                Message = "First commit",
                GitHubUrl = "https://github.com/test/active-bot-project/commit/1111111111111111111111111111111111111111",
                CommitDate = DateTime.UtcNow.AddMinutes(-20)
            };
            var c2 = new Commit
            {
                ProjectId = projectWithCommitsId,
                CommitHash = commit2Hash,
                Message = "Second commit",
                GitHubUrl = $"https://github.com/test/active-bot-project/commit/{commit2Hash}",
                CommitDate = DateTime.UtcNow.AddMinutes(-10)
            };
            db.Commits.AddRange(c1, c2);
            await db.SaveChangesAsync();

            commit1Id = c1.Id;
            commit2Id = c2.Id;
        }

        using var botClient = CreateBotClient(configuredFactory, botUserId);

        // GET /projects (пагинация)
        var projectsResp = await botClient.GetAsync("/api/integrations/bot/projects?page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, projectsResp.StatusCode);
        var projectsPage = await projectsResp.Content.ReadFromJsonAsync<PagedResultDto<ProjectDto>>(JsonOptions);
        Assert.NotNull(projectsPage);
        Assert.Equal(2, projectsPage.TotalCount);
        Assert.Equal(2, projectsPage.Items.Count);
        Assert.All(projectsPage.Items, p => Assert.Equal(userId, p.OwnerId));

        // Некорректная пагинация -> 400 VALIDATION_FAILED
        var invalidPageResp = await botClient.GetAsync("/api/integrations/bot/projects?page=0&pageSize=10");
        Assert.Equal(HttpStatusCode.BadRequest, invalidPageResp.StatusCode);
        var invalidPageProblem = await invalidPageResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal("VALIDATION_FAILED", invalidPageProblem?.Extensions["code"]?.ToString());

        // GET /projects/{projectSelector} (по имени и по ID)
        var projectByNameResp = await botClient.GetAsync("/api/integrations/bot/projects/ActiveBotProject");
        Assert.Equal(HttpStatusCode.OK, projectByNameResp.StatusCode);
        var projectByName = await projectByNameResp.Content.ReadFromJsonAsync<ProjectDto>(JsonOptions);
        Assert.Equal(projectWithCommitsId, projectByName?.Id);

        var missingProjectResp = await botClient.GetAsync("/api/integrations/bot/projects/DoesNotExist");
        Assert.Equal(HttpStatusCode.NotFound, missingProjectResp.StatusCode);

        // GET /analyses/latest до анализов -> 404 ANALYSIS_NOT_FOUND
        var noLatestResp = await botClient.GetAsync($"/api/integrations/bot/projects/{projectWithCommitsId}/analyses/latest");
        Assert.Equal(HttpStatusCode.NotFound, noLatestResp.StatusCode);
        var noLatestProblem = await noLatestResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal("ANALYSIS_NOT_FOUND", noLatestProblem?.Extensions["code"]?.ToString());

        // POST /analyses на проекте без коммитов -> 404 NO_COMMITS_IN_PROJECT
        var noCommitsResp = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/projects/{emptyProjectId}/analyses",
            new CreateProjectAnalysisDto());
        Assert.Equal(HttpStatusCode.NotFound, noCommitsResp.StatusCode);
        var noCommitsProblem = await noCommitsResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal("NO_COMMITS_IN_PROJECT", noCommitsProblem?.Extensions["code"]?.ToString());

        // POST /analyses без селектора -> 202 Accepted на последний коммит (commit2)
        var enqueueResp = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/projects/{projectWithCommitsId}/analyses",
            new CreateProjectAnalysisDto());
        Assert.Equal(HttpStatusCode.Accepted, enqueueResp.StatusCode);
        Assert.NotNull(enqueueResp.Headers.Location);
        Assert.Contains($"/api/integrations/bot/projects/{projectWithCommitsId}/analyses/", enqueueResp.Headers.Location!.AbsolutePath);

        var enqueuedAnalysis = await enqueueResp.Content.ReadFromJsonAsync<AnalysisDto>(JsonOptions);
        Assert.NotNull(enqueuedAnalysis);
        Assert.Equal(commit2Id, enqueuedAnalysis.CommitId);
        Assert.Equal(AnalysisStatus.Pending, enqueuedAnalysis.Status);

        // Повторный запуск того же коммита в очереди -> 409 ANALYSIS_ALREADY_QUEUED
        var duplicateEnqueueResp = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/projects/{projectWithCommitsId}/analyses",
            new CreateProjectAnalysisDto { CommitHash = commit2Hash });
        Assert.Equal(HttpStatusCode.Conflict, duplicateEnqueueResp.StatusCode);
        var conflictProblem = await duplicateEnqueueResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.Equal("ANALYSIS_ALREADY_QUEUED", conflictProblem?.Extensions["code"]?.ToString());

        // Запуск по CommitId (commit1)
        var enqueueC1Resp = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/projects/{projectWithCommitsId}/analyses",
            new CreateProjectAnalysisDto { CommitId = commit1Id });
        Assert.Equal(HttpStatusCode.Accepted, enqueueC1Resp.StatusCode);
        var analysisC1 = await enqueueC1Resp.Content.ReadFromJsonAsync<AnalysisDto>(JsonOptions);
        Assert.Equal(commit1Id, analysisC1?.CommitId);

        // GET /analyses (история)
        var historyResp = await botClient.GetAsync($"/api/integrations/bot/projects/{projectWithCommitsId}/analyses?page=1&pageSize=10");
        Assert.Equal(HttpStatusCode.OK, historyResp.StatusCode);
        var history = await historyResp.Content.ReadFromJsonAsync<PagedResultDto<AnalysisSummaryDto>>(JsonOptions);
        Assert.NotNull(history);
        Assert.Equal(2, history.TotalCount);
        Assert.Equal(2, history.Items.Count);

        // GET /analyses/latest и GET /analyses/{analysisId}
        var latestResp = await botClient.GetAsync($"/api/integrations/bot/projects/{projectWithCommitsId}/analyses/latest");
        Assert.Equal(HttpStatusCode.OK, latestResp.StatusCode);

        var byIdResp = await botClient.GetAsync($"/api/integrations/bot/projects/{projectWithCommitsId}/analyses/{enqueuedAnalysis.Id}");
        Assert.Equal(HttpStatusCode.OK, byIdResp.StatusCode);
        var fetchedAnalysis = await byIdResp.Content.ReadFromJsonAsync<AnalysisDto>(JsonOptions);
        Assert.Equal(enqueuedAnalysis.Id, fetchedAnalysis?.Id);
    }

    [Fact]
    public async Task BotIntegrationEndpoints_PreventIdor_CrossUserAndCrossProjectAccess()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(BotApiKeyAuthenticationDefaults.ConfigurationKeyPath, ConfiguredBotApiKey);
        });

        using var client = configuredFactory.CreateClient();
        var (owner1Id, _) = await RegisterAndAuthenticateAsync(client, "bot_idor_owner1");
        var (owner2Id, _) = await RegisterAndAuthenticateAsync(client, "bot_idor_owner2");

        const long bot1UserId = 770001L;
        await LinkBotAccountAsync(configuredFactory, owner1Id, bot1UserId, 880001L, "bot_idor_1");

        int owner1ProjectId;
        int owner2ProjectId;
        int owner2AnalysisId;

        using (var scope = configuredFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var p1 = new Project
            {
                Name = "Owner1Project",
                RepoUrl = "https://github.com/test/owner1",
                OwnerId = owner1Id
            };
            var p2 = new Project
            {
                Name = "Owner2Project",
                RepoUrl = "https://github.com/test/owner2",
                OwnerId = owner2Id
            };
            db.Projects.AddRange(p1, p2);
            await db.SaveChangesAsync();

            owner1ProjectId = p1.Id;
            owner2ProjectId = p2.Id;

            var c2 = new Commit
            {
                ProjectId = owner2ProjectId,
                CommitHash = "3333333333333333333333333333333333333333",
                Message = "Owner2 commit",
                GitHubUrl = "https://github.com/test/owner2/commit/3333333333333333333333333333333333333333",
                CommitDate = DateTime.UtcNow
            };
            db.Commits.Add(c2);
            await db.SaveChangesAsync();

            var a2 = new Analysis
            {
                CommitId = c2.Id,
                Status = AnalysisStatus.Completed,
                CreatedAt = DateTime.UtcNow
            };
            db.Analyses.Add(a2);
            await db.SaveChangesAsync();

            owner2AnalysisId = a2.Id;
        }

        using var botClient = CreateBotClient(configuredFactory, bot1UserId);

        // Попытка подмены ownerId через query не возвращает чужие проекты
        var listResp = await botClient.GetAsync($"/api/integrations/bot/projects?ownerId={owner2Id}");
        Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
        var list = await listResp.Content.ReadFromJsonAsync<PagedResultDto<ProjectDto>>(JsonOptions);
        Assert.NotNull(list);
        Assert.Single(list.Items);
        Assert.Equal(owner1ProjectId, list.Items[0].Id);

        // Попытка доступа к чужому проекту -> 403 Forbidden
        var foreignProjectResp = await botClient.GetAsync($"/api/integrations/bot/projects/{owner2ProjectId}");
        Assert.Equal(HttpStatusCode.Forbidden, foreignProjectResp.StatusCode);

        var foreignHistoryResp = await botClient.GetAsync($"/api/integrations/bot/projects/{owner2ProjectId}/analyses");
        Assert.Equal(HttpStatusCode.Forbidden, foreignHistoryResp.StatusCode);

        var foreignEnqueueResp = await botClient.PostAsJsonAsync(
            $"/api/integrations/bot/projects/{owner2ProjectId}/analyses",
            new CreateProjectAnalysisDto());
        Assert.Equal(HttpStatusCode.Forbidden, foreignEnqueueResp.StatusCode);

        // Попытка получить анализ чужого проекта через свой projectSelector -> 404 Not Found
        var crossProjectAnalysisResp = await botClient.GetAsync(
            $"/api/integrations/bot/projects/{owner1ProjectId}/analyses/{owner2AnalysisId}");
        Assert.Equal(HttpStatusCode.NotFound, crossProjectAnalysisResp.StatusCode);
    }

    [Fact]
    public async Task Dashboard_AccountNotifications_AndSyncEndpoints_WorkAndReturn404WhenUnlinkedOrMissing()
    {
        await _factory.ResetDatabaseAsync();

        using var configuredFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(BotApiKeyAuthenticationDefaults.ConfigurationKeyPath, ConfiguredBotApiKey);
        });

        using var userClient = configuredFactory.CreateClient();
        var (userId, _) = await RegisterAndAuthenticateAsync(userClient, "bot_stage62_user");

        const long unlinkedBotUserId = 888001;
        using var unlinkedBotClient = CreateBotClient(configuredFactory, unlinkedBotUserId);

        Assert.Equal(HttpStatusCode.NotFound, (await unlinkedBotClient.GetAsync("/api/integrations/bot/dashboard/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await unlinkedBotClient.GetAsync("/api/integrations/bot/account")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await unlinkedBotClient.PutAsJsonAsync("/api/integrations/bot/account/notifications", new UpdateBotNotificationsDto { IsEnabled = false })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await unlinkedBotClient.PostAsync("/api/integrations/bot/projects/1/sync", null)).StatusCode);

        const long linkedBotUserId = 888002;
        await LinkBotAccountAsync(configuredFactory, userId, linkedBotUserId, 999002, "stage62_tester");

        int projectId;
        using (var scope = configuredFactory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var project = new Project
            {
                Name = "BotStage62Repo",
                RepoUrl = "https://github.com/org/bot-stage62",
                OwnerId = userId
            };
            db.Projects.Add(project);
            await db.SaveChangesAsync();
            projectId = project.Id;
        }

        using var botClient = CreateBotClient(configuredFactory, linkedBotUserId);

        var dashResp = await botClient.GetAsync("/api/integrations/bot/dashboard/overview");
        Assert.Equal(HttpStatusCode.OK, dashResp.StatusCode);
        var overview = await dashResp.Content.ReadFromJsonAsync<DashboardOverviewDto>(JsonOptions);
        Assert.NotNull(overview);
        Assert.Equal(1, overview.Summary.ProjectsCount);

        var accountResp = await botClient.GetAsync("/api/integrations/bot/account");
        Assert.Equal(HttpStatusCode.OK, accountResp.StatusCode);
        var account = await accountResp.Content.ReadFromJsonAsync<BotAccountStatusDto>(JsonOptions);
        Assert.NotNull(account);
        Assert.True(account.IsLinked);
        Assert.True(account.IsNotificationsEnabled);

        var disableResp = await botClient.PutAsJsonAsync(
            "/api/integrations/bot/account/notifications",
            new UpdateBotNotificationsDto { IsEnabled = false });
        Assert.Equal(HttpStatusCode.OK, disableResp.StatusCode);
        var disabled = await disableResp.Content.ReadFromJsonAsync<BotAccountStatusDto>(JsonOptions);
        Assert.NotNull(disabled);
        Assert.False(disabled.IsNotificationsEnabled);

        var missingProjectSyncResp = await botClient.PostAsync("/api/integrations/bot/projects/999999/sync", null);
        Assert.Equal(HttpStatusCode.NotFound, missingProjectSyncResp.StatusCode);

        // Проект существует, но GitHub PAT не привязан -> 400 GITHUB_TOKEN_REQUIRED
        var syncNoPatResp = await botClient.PostAsync($"/api/integrations/bot/projects/{projectId}/sync", null);
        Assert.Equal(HttpStatusCode.BadRequest, syncNoPatResp.StatusCode);
        var syncProblem = await syncNoPatResp.Content.ReadFromJsonAsync<ProblemDetails>(JsonOptions);
        Assert.NotNull(syncProblem);
        Assert.Equal("GITHUB_TOKEN_REQUIRED", syncProblem.Extensions["code"]?.ToString());
    }

    private static HttpClient CreateBotClient(WebApplicationFactory<Program> factory, long? botUserId = null)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(BotApiKeyAuthenticationDefaults.HeaderName, ConfiguredBotApiKey);

        if (botUserId.HasValue)
        {
            client.DefaultRequestHeaders.Add(
                BotApiKeyAuthenticationDefaults.BotUserIdHeaderName,
                botUserId.Value.ToString());
        }

        return client;
    }

    private static async Task LinkBotAccountAsync(
        WebApplicationFactory<Program> factory,
        int userId,
        long botUserId,
        long botChatId,
        string botUsername)
    {
        using var scope = factory.Services.CreateScope();
        var botService = scope.ServiceProvider.GetRequiredService<BotIntegrationService>();
        var tokenDto = await botService.CreateLinkTokenAsync(userId);
        await botService.RedeemLinkTokenAsync(tokenDto.Token, botUserId, botChatId, botUsername);
    }

    private async Task<(int UserId, string Token)> RegisterAndAuthenticateAsync(HttpClient client, string username)
    {
        var registerResp = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = username,
            Password = "Password123!"
        });
        registerResp.EnsureSuccessStatusCode();

        var auth = await registerResp.Content.ReadFromJsonAsync<AuthResponseDto>(JsonOptions);
        Assert.NotNull(auth);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.AsNoTracking().SingleAsync(u => u.Username == username);

        return (user.Id, auth.AccessToken);
    }
}
