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
using Npgsql;
using Xunit;

namespace NetScope.Backend.Tests.Integration;

public sealed class AnalysisDeletionIntegrationTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;

    public AnalysisDeletionIntegrationTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task DeleteSingleAnalysis_CompletedAndFailed_SucceedsAndCascadesResults()
    {
        await _factory.ResetDatabaseAsync();
        var (userId, client) = await RegisterUserAsync("del_owner", isAdmin: false);

        int projectId;
        int completedId;
        int failedId;

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var project = new Project { Name = "DelProj", RepoUrl = "https://github.com/org/delproj", OwnerId = userId };
            db.Projects.Add(project);
            await db.SaveChangesAsync();
            projectId = project.Id;

            var commit = new Commit
            {
                ProjectId = projectId,
                CommitHash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                GitHubUrl = "https://github.com/org/delproj/commit/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                CommitDate = DateTime.UtcNow.AddMinutes(-10)
            };
            db.Commits.Add(commit);
            await db.SaveChangesAsync();

            var completed = new Analysis
            {
                CommitId = commit.Id,
                Status = AnalysisStatus.Completed,
                CreatedAt = DateTime.UtcNow.AddMinutes(-5),
                CompletedAt = DateTime.UtcNow.AddMinutes(-4)
            };
            var failed = new Analysis
            {
                CommitId = commit.Id,
                Status = AnalysisStatus.Failed,
                CreatedAt = DateTime.UtcNow.AddMinutes(-3),
                CompletedAt = DateTime.UtcNow.AddMinutes(-2),
                ErrorMessage = "Failed test"
            };
            db.Analyses.AddRange(completed, failed);
            await db.SaveChangesAsync();
            completedId = completed.Id;
            failedId = failed.Id;

            db.AnalysisResults.Add(new AnalysisResult
            {
                AnalysisId = completedId,
                RuleId = 1,
                FilePath = "Program.cs",
                LineNumber = 10,
                Rule = "CSHARP001",
                Message = "Too large",
                Severity = Severity.Warning,
                Recommendation = "Split"
            });
            await db.SaveChangesAsync();
        }

        // Удаление Completed через проектный маршрут
        var resp1 = await client.DeleteAsync($"/api/projects/{projectId}/analyses/{completedId}");
        Assert.Equal(HttpStatusCode.NoContent, resp1.StatusCode);

        // Удаление Failed через глобальный маршрут
        var resp2 = await client.DeleteAsync($"/api/analyses/{failedId}");
        Assert.Equal(HttpStatusCode.NoContent, resp2.StatusCode);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.False(await db.Analyses.AnyAsync(a => a.Id == completedId || a.Id == failedId));
            Assert.False(await db.AnalysisResults.AnyAsync(r => r.AnalysisId == completedId));
        }
    }

    [Fact]
    public async Task DeleteSingleAnalysis_PendingAndRunning_ReturnsConflict409()
    {
        await _factory.ResetDatabaseAsync();
        var (userId, client) = await RegisterUserAsync("active_owner", isAdmin: false);

        int projectId;
        int pendingId;
        int runningId;

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var project = new Project { Name = "ActiveProj", RepoUrl = "https://github.com/org/active", OwnerId = userId };
            db.Projects.Add(project);
            await db.SaveChangesAsync();
            projectId = project.Id;

            var commit = new Commit
            {
                ProjectId = projectId,
                CommitHash = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                GitHubUrl = "https://github.com/org/active/commit/bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                CommitDate = DateTime.UtcNow.AddMinutes(-5)
            };
            db.Commits.Add(commit);
            await db.SaveChangesAsync();

            var pending = new Analysis { CommitId = commit.Id, Status = AnalysisStatus.Pending, CreatedAt = DateTime.UtcNow };
            var running = new Analysis
            {
                CommitId = commit.Id,
                Status = AnalysisStatus.Running,
                CreatedAt = DateTime.UtcNow,
                StartedAt = DateTime.UtcNow,
                ExecutionToken = Guid.NewGuid()
            };
            db.Analyses.AddRange(pending, running);
            await db.SaveChangesAsync();
            pendingId = pending.Id;
            runningId = running.Id;
        }

        var respPending = await client.DeleteAsync($"/api/projects/{projectId}/analyses/{pendingId}");
        Assert.Equal(HttpStatusCode.Conflict, respPending.StatusCode);
        Assert.Contains("ANALYSIS_IN_PROGRESS", await respPending.Content.ReadAsStringAsync());

        var respRunning = await client.DeleteAsync($"/api/analyses/{runningId}");
        Assert.Equal(HttpStatusCode.Conflict, respRunning.StatusCode);
        Assert.Contains("ANALYSIS_IN_PROGRESS", await respRunning.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task DeleteSingleAnalysis_WithActiveAdvisoryLock_ReturnsConflict409()
    {
        await _factory.ResetDatabaseAsync();
        var (userId, client) = await RegisterUserAsync("lock_owner", isAdmin: false);

        int projectId;
        int analysisId;

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var project = new Project { Name = "LockProj", RepoUrl = "https://github.com/org/lockproj", OwnerId = userId };
            db.Projects.Add(project);
            await db.SaveChangesAsync();
            projectId = project.Id;

            var commit = new Commit
            {
                ProjectId = projectId,
                CommitHash = "cccccccccccccccccccccccccccccccccccccccc",
                GitHubUrl = "https://github.com/org/lockproj/commit/cccccccccccccccccccccccccccccccccccccccc",
                CommitDate = DateTime.UtcNow.AddMinutes(-5)
            };
            db.Commits.Add(commit);
            await db.SaveChangesAsync();

            var analysis = new Analysis
            {
                CommitId = commit.Id,
                Status = AnalysisStatus.Completed,
                CreatedAt = DateTime.UtcNow.AddMinutes(-2),
                CompletedAt = DateTime.UtcNow.AddMinutes(-1)
            };
            db.Analyses.Add(analysis);
            await db.SaveChangesAsync();
            analysisId = analysis.Id;
        }

        await using var lockConn = new NpgsqlConnection(_factory.ConnectionString);
        await lockConn.OpenAsync();
        await using (var cmd = lockConn.CreateCommand())
        {
            cmd.CommandText = "SELECT pg_try_advisory_lock_shared(hashtext('netscope_analysis_workspace'), @id);";
            cmd.Parameters.AddWithValue("id", analysisId);
            var locked = await cmd.ExecuteScalarAsync();
            Assert.Equal(true, locked);
        }

        var resp = await client.DeleteAsync($"/api/projects/{projectId}/analyses/{analysisId}");
        Assert.Equal(HttpStatusCode.Conflict, resp.StatusCode);
        Assert.Contains("ANALYSIS_IN_PROGRESS", await resp.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task DeleteSingleAnalysis_OtherUserReturns403_AndMissingOrWrongProjectReturns404()
    {
        await _factory.ResetDatabaseAsync();
        var (ownerId, ownerClient) = await RegisterUserAsync("own_u1", isAdmin: false);
        var (_, otherClient) = await RegisterUserAsync("other_u2", isAdmin: false);

        int proj1Id;
        int proj2Id;
        int analysis1Id;

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var p1 = new Project { Name = "P1", RepoUrl = "https://github.com/org/p1", OwnerId = ownerId };
            var p2 = new Project { Name = "P2", RepoUrl = "https://github.com/org/p2", OwnerId = ownerId };
            db.Projects.AddRange(p1, p2);
            await db.SaveChangesAsync();
            proj1Id = p1.Id;
            proj2Id = p2.Id;

            var c1 = new Commit
            {
                ProjectId = proj1Id,
                CommitHash = "dddddddddddddddddddddddddddddddddddddddd",
                GitHubUrl = "https://github.com/org/p1/commit/dddddddddddddddddddddddddddddddddddddddd",
                CommitDate = DateTime.UtcNow
            };
            db.Commits.Add(c1);
            await db.SaveChangesAsync();

            var a1 = new Analysis
            {
                CommitId = c1.Id,
                Status = AnalysisStatus.Completed,
                CreatedAt = DateTime.UtcNow,
                CompletedAt = DateTime.UtcNow
            };
            db.Analyses.Add(a1);
            await db.SaveChangesAsync();
            analysis1Id = a1.Id;
        }

        // Чужой пользователь -> 403
        var forbiddenProjectResp = await otherClient.DeleteAsync($"/api/projects/{proj1Id}/analyses/{analysis1Id}");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenProjectResp.StatusCode);

        var forbiddenGlobalResp = await otherClient.DeleteAsync($"/api/analyses/{analysis1Id}");
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenGlobalResp.StatusCode);

        // Анализ принадлежит другому проекту владельца -> 404
        var wrongProjectResp = await ownerClient.DeleteAsync($"/api/projects/{proj2Id}/analyses/{analysis1Id}");
        Assert.Equal(HttpStatusCode.NotFound, wrongProjectResp.StatusCode);

        // Несуществующий анализ -> 404
        var missingResp = await ownerClient.DeleteAsync("/api/analyses/999999");
        Assert.Equal(HttpStatusCode.NotFound, missingResp.StatusCode);
    }

    [Fact]
    public async Task DeleteFailedProjectAnalyses_DeletesOnlyFailed_AndRequiresStatusFailed()
    {
        await _factory.ResetDatabaseAsync();
        var (userId, client) = await RegisterUserAsync("bulk_owner", isAdmin: false);

        int projectId;
        int completedId;
        int runningId;

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var project = new Project { Name = "BulkProj", RepoUrl = "https://github.com/org/bulk", OwnerId = userId };
            db.Projects.Add(project);
            await db.SaveChangesAsync();
            projectId = project.Id;

            var commit = new Commit
            {
                ProjectId = projectId,
                CommitHash = "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee",
                GitHubUrl = "https://github.com/org/bulk/commit/eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee",
                CommitDate = DateTime.UtcNow
            };
            db.Commits.Add(commit);
            await db.SaveChangesAsync();

            var failed1 = new Analysis { CommitId = commit.Id, Status = AnalysisStatus.Failed, CreatedAt = DateTime.UtcNow };
            var failed2 = new Analysis { CommitId = commit.Id, Status = AnalysisStatus.Failed, CreatedAt = DateTime.UtcNow };
            var completed = new Analysis { CommitId = commit.Id, Status = AnalysisStatus.Completed, CreatedAt = DateTime.UtcNow };
            var running = new Analysis { CommitId = commit.Id, Status = AnalysisStatus.Running, CreatedAt = DateTime.UtcNow };
            db.Analyses.AddRange(failed1, failed2, completed, running);
            await db.SaveChangesAsync();
            completedId = completed.Id;
            runningId = running.Id;
        }

        // Без status=Failed -> 400
        var badReq1 = await client.DeleteAsync($"/api/projects/{projectId}/analyses");
        Assert.Equal(HttpStatusCode.BadRequest, badReq1.StatusCode);

        var badReq2 = await client.DeleteAsync($"/api/projects/{projectId}/analyses?status=Completed");
        Assert.Equal(HttpStatusCode.BadRequest, badReq2.StatusCode);

        // С status=Failed -> 200 и DeletedCount = 2
        var okResp = await client.DeleteAsync($"/api/projects/{projectId}/analyses?status=Failed");
        Assert.Equal(HttpStatusCode.OK, okResp.StatusCode);
        var dto = await okResp.Content.ReadFromJsonAsync<DeleteAnalysesResultDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.NotNull(dto);
        Assert.Equal(2, dto.DeletedCount);

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var remainingIds = await db.Analyses.Where(a => a.Commit.ProjectId == projectId).Select(a => a.Id).ToListAsync();
            Assert.Equal(2, remainingIds.Count);
            Assert.Contains(completedId, remainingIds);
            Assert.Contains(runningId, remainingIds);
        }
    }

    private async Task<(int UserId, HttpClient Client)> RegisterUserAsync(string username, bool isAdmin)
    {
        var regClient = _factory.CreateClient();
        var regResp = await regClient.PostAsJsonAsync("/api/auth/register", new RegisterDto
        {
            Username = username,
            Password = "Password123!"
        });
        regResp.EnsureSuccessStatusCode();

        int userId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync(u => u.Username == username);
            userId = user.Id;
            if (isAdmin)
            {
                user.RoleId = 1;
                await db.SaveChangesAsync();
            }
        }

        var loginResp = await regClient.PostAsJsonAsync("/api/auth/login", new LoginDto
        {
            Username = username,
            Password = "Password123!"
        });
        loginResp.EnsureSuccessStatusCode();
        var auth = await loginResp.Content.ReadFromJsonAsync<AuthResponseDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        regClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth!.AccessToken);
        return (userId, regClient);
    }
}
