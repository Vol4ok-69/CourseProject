using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetScope.Backend.Api.Authentication;
using NetScope.Backend.Api.Common;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using Xunit;

namespace NetScope.Backend.Tests.Integration;

public sealed class AnalysisComparisonIntegrationTests : IClassFixture<ApiWebApplicationFactory>
{
    private const string ConfiguredBotApiKey = "compare-integration-test-bot-key-32chars!";
    private readonly ApiWebApplicationFactory _factory;

    public AnalysisComparisonIntegrationTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task CompareEndpoints_SupportAllModes_Errors_AccessControl_AndBotApiKey()
    {
        await _factory.ResetDatabaseAsync();

        var customFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting(BotApiKeyAuthenticationDefaults.ConfigurationKeyPath, ConfiguredBotApiKey);
        });

        using var ownerClient = await CreateAuthenticatedClientAsync(customFactory, "cmp_owner");
        using var otherClient = await CreateAuthenticatedClientAsync(customFactory, "cmp_other");

        int ownerId;
        int projectId;
        int commit1Id;
        int commit2Id;
        int analysis1Id;
        int analysis2Id;
        int pendingAnalysisId;
        int failedAnalysisId;
        const string commit1Hash = "a1b2c3d411111111111111111111111111111111";
        const string commit2Hash = "e5f6a7b822222222222222222222222222222222";
        const long botUserId = 90012345L;

        await using (var scope = customFactory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var owner = await db.Users.FirstAsync(u => u.Username == "cmp_owner");
            ownerId = owner.Id;

            var rule1 = await db.AnalysisRules.FirstAsync(r => r.Code == "CSHARP001");
            var rule2 = await db.AnalysisRules.FirstAsync(r => r.Code == "SQL001");

            var project = new Project { Name = "CompareProject", RepoUrl = "https://github.com/org/cmp", OwnerId = ownerId };
            db.Projects.Add(project);
            await db.SaveChangesAsync();
            projectId = project.Id;

            var c1 = new Commit { ProjectId = projectId, CommitHash = commit1Hash, CommitDate = DateTime.UtcNow.AddHours(-2), GitHubUrl = $"https://github.com/org/cmp/commit/{commit1Hash}", Message = "c1" };
            var c2 = new Commit { ProjectId = projectId, CommitHash = commit2Hash, CommitDate = DateTime.UtcNow.AddHours(-1), GitHubUrl = $"https://github.com/org/cmp/commit/{commit2Hash}", Message = "c2" };
            db.Commits.AddRange(c1, c2);
            await db.SaveChangesAsync();
            commit1Id = c1.Id;
            commit2Id = c2.Id;

            var a1 = new Analysis { CommitId = commit1Id, Status = AnalysisStatus.Completed, CreatedAt = DateTime.UtcNow.AddMinutes(-40), CompletedAt = DateTime.UtcNow.AddMinutes(-39) };
            var a2 = new Analysis { CommitId = commit2Id, Status = AnalysisStatus.Completed, CreatedAt = DateTime.UtcNow.AddMinutes(-20), CompletedAt = DateTime.UtcNow.AddMinutes(-19) };
            var aPending = new Analysis { CommitId = commit2Id, Status = AnalysisStatus.Pending, CreatedAt = DateTime.UtcNow.AddMinutes(-10) };
            var aFailed = new Analysis { CommitId = commit2Id, Status = AnalysisStatus.Failed, CreatedAt = DateTime.UtcNow.AddMinutes(-5) };
            db.Analyses.AddRange(a1, a2, aPending, aFailed);
            await db.SaveChangesAsync();
            analysis1Id = a1.Id;
            analysis2Id = a2.Id;
            pendingAnalysisId = aPending.Id;
            failedAnalysisId = aFailed.Id;

            db.AnalysisResults.AddRange(
                new AnalysisResult { AnalysisId = analysis1Id, RuleId = rule1.Id, FilePath = "src/A.cs", LineNumber = 10, Message = "Large class", Severity = Severity.Warning },
                new AnalysisResult { AnalysisId = analysis1Id, RuleId = rule2.Id, FilePath = "src/Db.cs", LineNumber = 20, Message = "Unsafe SQL", Severity = Severity.Critical },
                new AnalysisResult { AnalysisId = analysis2Id, RuleId = rule1.Id, FilePath = "src/A.cs", LineNumber = 15, Message = "Large class", Severity = Severity.Warning },
                new AnalysisResult { AnalysisId = analysis2Id, RuleId = rule2.Id, FilePath = "src/New.cs", LineNumber = 5, Message = "New unsafe SQL", Severity = Severity.Critical });

            db.BotAccounts.Add(new BotAccount
            {
                UserId = ownerId,
                BotUserId = botUserId,
                BotChatId = botUserId,
                IsNotificationsEnabled = true,
                LinkedAt = DateTime.UtcNow
            });

            await db.SaveChangesAsync();
        }

        var jsonOptions = CreateJsonOptions();

        // 1. Два анализа
        var pairResp = await ownerClient.GetAsync($"/api/projects/{projectId}/analyses/compare?baseAnalysisId={analysis1Id}&targetAnalysisId={analysis2Id}");
        Assert.Equal(HttpStatusCode.OK, pairResp.StatusCode);
        var pairDto = await pairResp.Content.ReadFromJsonAsync<AnalysisComparisonDto>(jsonOptions);
        Assert.NotNull(pairDto);
        Assert.Equal(analysis1Id, pairDto.BaseAnalysis.Id);
        Assert.Equal(analysis2Id, pairDto.TargetAnalysis.Id);
        Assert.Equal(1, pairDto.Summary.AddedCount);
        Assert.Equal(1, pairDto.Summary.ResolvedCount);
        Assert.Equal(1, pairDto.Summary.UnchangedCount);
        Assert.Equal(0, pairDto.Summary.NetDelta);

        // 2. Сравнение с предыдущим (только targetAnalysisId)
        var prevResp = await ownerClient.GetAsync($"/api/projects/{projectId}/analyses/compare?targetAnalysisId={analysis2Id}");
        Assert.Equal(HttpStatusCode.OK, prevResp.StatusCode);
        var prevDto = await prevResp.Content.ReadFromJsonAsync<AnalysisComparisonDto>(jsonOptions);
        Assert.NotNull(prevDto);
        Assert.Equal(analysis1Id, prevDto.BaseAnalysis.Id);
        Assert.Equal(analysis2Id, prevDto.TargetAnalysis.Id);

        // 3. Два коммита
        var commitsResp = await ownerClient.GetAsync($"/api/projects/{projectId}/analyses/compare?baseCommit={commit1Hash[..8]}&targetCommit={commit2Hash[..8]}");
        Assert.Equal(HttpStatusCode.OK, commitsResp.StatusCode);
        var commitsDto = await commitsResp.Content.ReadFromJsonAsync<AnalysisComparisonDto>(jsonOptions);
        Assert.NotNull(commitsDto);
        Assert.Equal(commit1Id, commitsDto.BaseAnalysis.CommitId);
        Assert.Equal(commit2Id, commitsDto.TargetAnalysis.CommitId);

        // 4. 400 при некорректных параметрах
        var badResp = await ownerClient.GetAsync($"/api/projects/{projectId}/analyses/compare?baseAnalysisId={analysis1Id}&targetAnalysisId={analysis1Id}");
        Assert.Equal(HttpStatusCode.BadRequest, badResp.StatusCode);

        var mixedResp = await ownerClient.GetAsync($"/api/projects/{projectId}/analyses/compare?targetAnalysisId={analysis2Id}&baseCommit={commit1Hash[..8]}");
        Assert.Equal(HttpStatusCode.BadRequest, mixedResp.StatusCode);

        // 5. 403 при доступе к чужому проекту
        var forbiddenResp = await otherClient.GetAsync($"/api/projects/{projectId}/analyses/compare?targetAnalysisId={analysis2Id}");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);

        // 6. 404 при отсутствии предыдущего Completed анализа
        var noPrevResp = await ownerClient.GetAsync($"/api/projects/{projectId}/analyses/compare?targetAnalysisId={analysis1Id}");
        Assert.Equal(HttpStatusCode.NotFound, noPrevResp.StatusCode);

        // 7. 409 ANALYSIS_NOT_COMPLETED для Pending и Failed
        var pendingResp = await ownerClient.GetAsync($"/api/projects/{projectId}/analyses/compare?baseAnalysisId={analysis1Id}&targetAnalysisId={pendingAnalysisId}");
        Assert.Equal(HttpStatusCode.Conflict, pendingResp.StatusCode);
        Assert.Equal(ApiErrorCodes.AnalysisNotCompleted, await ReadErrorCodeAsync(pendingResp));

        var failedResp = await ownerClient.GetAsync($"/api/projects/{projectId}/analyses/compare?baseAnalysisId={analysis1Id}&targetAnalysisId={failedAnalysisId}");
        Assert.Equal(HttpStatusCode.Conflict, failedResp.StatusCode);
        Assert.Equal(ApiErrorCodes.AnalysisNotCompleted, await ReadErrorCodeAsync(failedResp));

        // 8. Проверка BotIntegration эндпоинта с BotApiKey
        using var botClient = customFactory.CreateClient();
        botClient.DefaultRequestHeaders.Add(BotApiKeyAuthenticationDefaults.HeaderName, ConfiguredBotApiKey);
        botClient.DefaultRequestHeaders.Add(BotApiKeyAuthenticationDefaults.BotUserIdHeaderName, botUserId.ToString());

        var botResp = await botClient.GetAsync($"/api/integrations/bot/projects/{projectId}/analyses/compare?baseAnalysisId={analysis1Id}&targetAnalysisId={analysis2Id}");
        Assert.Equal(HttpStatusCode.OK, botResp.StatusCode);
        var botDto = await botResp.Content.ReadFromJsonAsync<AnalysisComparisonDto>(jsonOptions);
        Assert.NotNull(botDto);
        Assert.Equal(analysis1Id, botDto.BaseAnalysis.Id);
        Assert.Equal(analysis2Id, botDto.TargetAnalysis.Id);
    }

    private static async Task<HttpClient> CreateAuthenticatedClientAsync(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory,
        string username)
    {
        var client = factory.CreateClient();
        var regResp = await client.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = username,
            Password = "StrongPassword123!"
        });
        regResp.EnsureSuccessStatusCode();
        var auth = await regResp.Content.ReadFromJsonAsync<AuthResponseDto>(CreateJsonOptions());
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return client;
    }

    private static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("code", out var codeProp) ? codeProp.GetString() : null;
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
