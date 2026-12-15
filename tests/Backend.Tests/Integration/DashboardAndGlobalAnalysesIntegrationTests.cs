using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace NetScope.Backend.Tests.Integration;

public sealed class DashboardAndGlobalAnalysesIntegrationTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;

    public DashboardAndGlobalAnalysesIntegrationTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GlobalAnalyses_And_Dashboard_RequireAuthentication()
    {
        await _factory.ResetDatabaseAsync();
        using var client = _factory.CreateClient();

        var analysesResp = await client.GetAsync("/api/analyses");
        Assert.Equal(HttpStatusCode.Unauthorized, analysesResp.StatusCode);

        var dashboardResp = await client.GetAsync("/api/dashboard/overview");
        Assert.Equal(HttpStatusCode.Unauthorized, dashboardResp.StatusCode);
    }

    [Fact]
    public async Task DashboardOverview_EmptyState_ReturnsZeroCountersAndEmptyLists()
    {
        await _factory.ResetDatabaseAsync();
        using var client = await CreateAuthenticatedClientAsync("empty_dash_user", isAdmin: false);

        var resp = await client.GetAsync("/api/dashboard/overview");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        var dto = await resp.Content.ReadFromJsonAsync<DashboardOverviewDto>(ApiJsonOptions());
        Assert.NotNull(dto);
        Assert.Equal(0, dto.Summary.ProjectsCount);
        Assert.Equal(0, dto.Summary.AnalysesCount);
        Assert.Equal(0, dto.Summary.ActiveAnalysesCount);
        Assert.Equal(0, dto.Summary.TotalFindingsCount);
        Assert.Empty(dto.RecentProjects);
        Assert.Empty(dto.RecentAnalyses);
    }

    [Fact]
    public async Task GlobalAnalyses_And_Dashboard_RespectIsolationFiltersPaginationAndAggregates()
    {
        await _factory.ResetDatabaseAsync();

        var (user1Id, user1Client) = await RegisterUserAsync("stage0_user1", isAdmin: false);
        var (user2Id, user2Client) = await RegisterUserAsync("stage0_user2", isAdmin: false);
        var (_, adminClient) = await RegisterUserAsync("stage0_admin", isAdmin: true);

        int proj1Id;
        int proj2Id;
        int otherProjId;

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var rule = await db.AnalysisRules.FirstOrDefaultAsync();
            if (rule is null)
            {
                rule = new AnalysisRule
                {
                    Code = "TEST001",
                    Name = "Test Rule",
                    Description = "Test rule",
                    AnalyzerType = AnalyzerType.CSharp,
                    DefaultSeverity = Severity.Warning
                };
                db.AnalysisRules.Add(rule);
                await db.SaveChangesAsync();
            }

            var proj1 = new Project { Name = "Proj1", RepoUrl = "https://github.com/org/proj1", OwnerId = user1Id };
            var proj2 = new Project { Name = "Proj2", RepoUrl = "https://github.com/org/proj2", OwnerId = user1Id };
            var otherProj = new Project { Name = "OtherProj", RepoUrl = "https://github.com/org/other", OwnerId = user2Id };
            db.Projects.AddRange(proj1, proj2, otherProj);
            await db.SaveChangesAsync();

            proj1Id = proj1.Id;
            proj2Id = proj2.Id;
            otherProjId = otherProj.Id;

            db.ProjectRuleSettings.Add(new ProjectRuleSetting
            {
                ProjectId = proj1.Id,
                RuleId = rule.Id,
                IsEnabled = false
            });

            var c1 = new Commit { ProjectId = proj1.Id, CommitHash = "1111111111111111111111111111111111111111", CommitDate = DateTime.UtcNow.AddHours(-3), GitHubUrl = "https://github.com/org/proj1/commit/1111111111111111111111111111111111111111", Message = "first" };
            var c2 = new Commit { ProjectId = proj2.Id, CommitHash = "2222222222222222222222222222222222222222", CommitDate = DateTime.UtcNow.AddHours(-2), GitHubUrl = "https://github.com/org/proj2/commit/2222222222222222222222222222222222222222", Message = "second" };
            var c3 = new Commit { ProjectId = otherProj.Id, CommitHash = "3333333333333333333333333333333333333333", CommitDate = DateTime.UtcNow.AddHours(-1), GitHubUrl = "https://github.com/org/other/commit/3333333333333333333333333333333333333333", Message = "other" };
            db.Commits.AddRange(c1, c2, c3);
            await db.SaveChangesAsync();

            var a1Old = new Analysis { CommitId = c1.Id, Status = AnalysisStatus.Completed, CreatedAt = DateTime.UtcNow.AddMinutes(-30), CompletedAt = DateTime.UtcNow.AddMinutes(-29) };
            var a1Latest = new Analysis { CommitId = c1.Id, Status = AnalysisStatus.Completed, CreatedAt = DateTime.UtcNow.AddMinutes(-10), CompletedAt = DateTime.UtcNow.AddMinutes(-9) };
            var a2Pending = new Analysis { CommitId = c2.Id, Status = AnalysisStatus.Pending, CreatedAt = DateTime.UtcNow.AddMinutes(-5) };
            var aOther = new Analysis { CommitId = c3.Id, Status = AnalysisStatus.Running, CreatedAt = DateTime.UtcNow.AddMinutes(-2) };
            db.Analyses.AddRange(a1Old, a1Latest, a2Pending, aOther);
            await db.SaveChangesAsync();

            // Исторический анализ proj1 (НЕ должен попадать в Summary.TotalFindingsCount)
            db.AnalysisResults.Add(new AnalysisResult
            {
                AnalysisId = a1Old.Id,
                RuleId = rule.Id,
                Rule = rule.Code,
                FilePath = "Old.cs",
                LineNumber = 1,
                Message = "old finding",
                Severity = Severity.Critical
            });

            // Последний анализ proj1 (ДОЛЖЕН попадать в Summary)
            db.AnalysisResults.AddRange(
                new AnalysisResult { AnalysisId = a1Latest.Id, RuleId = rule.Id, Rule = rule.Code, FilePath = "A.cs", LineNumber = 1, Message = "c", Severity = Severity.Critical },
                new AnalysisResult { AnalysisId = a1Latest.Id, RuleId = rule.Id, Rule = rule.Code, FilePath = "B.cs", LineNumber = 2, Message = "e", Severity = Severity.Error },
                new AnalysisResult { AnalysisId = a1Latest.Id, RuleId = rule.Id, Rule = rule.Code, FilePath = "C.cs", LineNumber = 3, Message = "w", Severity = Severity.Warning },
                new AnalysisResult { AnalysisId = a1Latest.Id, RuleId = rule.Id, Rule = rule.Code, FilePath = "D.cs", LineNumber = 4, Message = "i", Severity = Severity.Info }
            );
            await db.SaveChangesAsync();
        }

        var jsonOpts = ApiJsonOptions();

        // 1. User1 видит только свои анализы (даже при all=true)
        var user1List = await user1Client.GetFromJsonAsync<PagedResultDto<GlobalAnalysisListItemDto>>("/api/analyses?all=true", jsonOpts);
        Assert.NotNull(user1List);
        Assert.Equal(3, user1List.TotalCount);
        Assert.All(user1List.Items, i => Assert.NotEqual(otherProjId, i.ProjectId));

        // Проверка агрегатов в элементе a1Latest
        var latestItem = user1List.Items.Single(i => i.ProjectId == proj1Id && i.CommitMessage == "first" && i.FindingsCount == 4);
        Assert.Equal(1, latestItem.CriticalCount);
        Assert.Equal(1, latestItem.ErrorCount);
        Assert.Equal(1, latestItem.WarningCount);
        Assert.Equal(1, latestItem.InfoCount);

        // 2. Admin с all=true видит все 4 анализа
        var adminAll = await adminClient.GetFromJsonAsync<PagedResultDto<GlobalAnalysisListItemDto>>("/api/analyses?all=true", jsonOpts);
        Assert.NotNull(adminAll);
        Assert.Equal(4, adminAll.TotalCount);

        // 3. Фильтры и валидация
        var filteredByProject = await user1Client.GetFromJsonAsync<PagedResultDto<GlobalAnalysisListItemDto>>($"/api/analyses?projectId={proj2Id}", jsonOpts);
        Assert.NotNull(filteredByProject);
        Assert.Equal(1, filteredByProject.TotalCount);
        Assert.Equal(AnalysisStatus.Pending, filteredByProject.Items[0].Status);

        var filteredByStatus = await user1Client.GetFromJsonAsync<PagedResultDto<GlobalAnalysisListItemDto>>("/api/analyses?status=Completed", jsonOpts);
        Assert.NotNull(filteredByStatus);
        Assert.Equal(2, filteredByStatus.TotalCount);

        Assert.Equal(HttpStatusCode.Forbidden, (await user1Client.GetAsync($"/api/analyses?projectId={otherProjId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await user1Client.GetAsync("/api/analyses?projectId=999999")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user1Client.GetAsync("/api/analyses?projectId=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user1Client.GetAsync("/api/analyses?page=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user1Client.GetAsync("/api/analyses?pageSize=0")).StatusCode);

        // Clamp pageSize > 100
        var clamped = await user1Client.GetFromJsonAsync<PagedResultDto<GlobalAnalysisListItemDto>>("/api/analyses?pageSize=500", jsonOpts);
        Assert.NotNull(clamped);
        Assert.Equal(100, clamped.PageSize);

        // 4. Dashboard overview для User1
        var user1Dash = await user1Client.GetFromJsonAsync<DashboardOverviewDto>("/api/dashboard/overview?all=true", jsonOpts);
        Assert.NotNull(user1Dash);
        Assert.Equal(2, user1Dash.Summary.ProjectsCount);
        Assert.Equal(3, user1Dash.Summary.AnalysesCount);
        Assert.Equal(1, user1Dash.Summary.ActiveAnalysesCount); // только a2Pending
        Assert.Equal(4, user1Dash.Summary.TotalFindingsCount);  // только a1Latest, без a1Old!
        Assert.Equal(1, user1Dash.Summary.CriticalCount);
        Assert.Equal(1, user1Dash.Summary.ErrorCount);
        Assert.Equal(1, user1Dash.Summary.WarningCount);
        Assert.Equal(1, user1Dash.Summary.InfoCount);

        var proj1Card = user1Dash.RecentProjects.Single(p => p.Id == proj1Id);
        Assert.Equal(2, proj1Card.AnalysesCount);
        Assert.Equal(4, proj1Card.LatestFindingsCount);
        Assert.Equal(1, proj1Card.LatestCriticalCount);
        Assert.Equal(1, proj1Card.DisabledRulesCount);

        // 5. Dashboard overview для Admin с all=true
        var adminDash = await adminClient.GetFromJsonAsync<DashboardOverviewDto>("/api/dashboard/overview?all=true", jsonOpts);
        Assert.NotNull(adminDash);
        Assert.Equal(3, adminDash.Summary.ProjectsCount);
        Assert.Equal(4, adminDash.Summary.AnalysesCount);
        Assert.Equal(2, adminDash.Summary.ActiveAnalysesCount); // a2Pending + aOther
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(string username, bool isAdmin)
        => (await RegisterUserAsync(username, isAdmin)).Client;

    private async Task<(int UserId, HttpClient Client)> RegisterUserAsync(string username, bool isAdmin)
    {
        var client = _factory.CreateClient();
        var regResp = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = username,
            Password = "Password123!"
        });
        regResp.EnsureSuccessStatusCode();
        var auth = await regResp.Content.ReadFromJsonAsync<AuthResponseDto>();
        Assert.NotNull(auth);

        int userId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync(u => u.Username == username);
            userId = user.Id;

            if (isAdmin)
            {
                var adminRole = await db.Roles.SingleAsync(r => r.Name == "Admin");
                user.RoleId = adminRole.Id;
                await db.SaveChangesAsync();

                var loginResp = await client.PostAsJsonAsync("/api/auth/login", new LoginDto
                {
                    Username = username,
                    Password = "Password123!"
                });
                loginResp.EnsureSuccessStatusCode();
                auth = await loginResp.Content.ReadFromJsonAsync<AuthResponseDto>();
                Assert.NotNull(auth);
            }
        }

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (userId, client);
    }

    private static JsonSerializerOptions ApiJsonOptions() => new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };
}
