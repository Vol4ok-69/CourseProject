using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using NetScope.Backend.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace NetScope.Backend.Tests.Integration;

public class ProjectAnalysesLocationIntegrationTests : IClassFixture<ApiWebApplicationFactory>
{
    private readonly ApiWebApplicationFactory _factory;

    public ProjectAnalysesLocationIntegrationTests(ApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private async Task<(User owner, Project project, Commit commit, string token)> SeedAsync()
    {
        await _factory.ResetDatabaseAsync();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var role = db.Roles.Find(2);
        if (role is null)
        {
            role = new Role { Id = 2, Name = "User" };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
        }
        var user = new User { Id = 1, Username = "owner", PasswordHash = "hash", RoleId = 2, Role = role };
        var token = _factory.GenerateValidToken(user);
        db.Users.Add(user);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "https://github.com/repo", OwnerId = 1 };
        db.Projects.Add(project);
        var commit = new Commit
        {
            GitHubUrl = "https://github.com/org/repo/commit/test",
            Id = 20,
            ProjectId = 10,
            CommitHash = "abcdef0123456789",
            CommitDate = DateTime.UtcNow
        };
        db.Commits.Add(commit);
        await db.SaveChangesAsync();

        return (user, project, commit, token);
    }

    [Fact]
    public async Task Create_ByProject_Returns202AndValidLocation()
    {
        var (user, project, commit, token) = await SeedAsync();
        using var client = _factory.CreateAuthenticatedClient(token);

        var resp = await client.PostAsJsonAsync($"/api/projects/{project.Id}/analyses", new CreateProjectAnalysisDto { CommitId = commit.Id });
        Assert.Equal(HttpStatusCode.Accepted, resp.StatusCode);

        Assert.NotNull(resp.Headers.Location);
        var location = resp.Headers.Location.ToString();
        Assert.Contains($"/api/projects/{project.Id}/analyses/", location);

        var segments = location.TrimEnd('/').Split('/');
        var analysisId = int.Parse(segments[^1]);
        Assert.Contains($"/api/projects/{project.Id}/analyses/{analysisId}", location);

        var getResp = await client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };
        var dto = await getResp.Content.ReadFromJsonAsync<AnalysisDto>(options);
        Assert.NotNull(dto);
        Assert.Equal(analysisId, dto!.Id);
        Assert.Equal(commit.Id, dto.CommitId);
    }

    [Fact]
    public async Task Create_WithoutCommitSelector_UsesLatestCommitByDateAndId()
    {
        await _factory.ResetDatabaseAsync();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var role = db.Roles.Find(2);
        if (role is null)
        {
            role = new Role { Id = 2, Name = "User" };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
        }
        var user = new User { Id = 1, Username = "owner", PasswordHash = "hash", RoleId = 2, Role = role };
        var token = _factory.GenerateValidToken(user);
        db.Users.Add(user);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "https://github.com/repo", OwnerId = 1 };
        db.Projects.Add(project);
        var sameDate = DateTime.UtcNow;
        var older = new Commit
        {
            GitHubUrl = "https://github.com/org/repo/commit/test",
            Id = 1,
            ProjectId = 10,
            CommitHash = "1111111111111111",
            CommitDate = sameDate.AddDays(-1)
        };
        var first = new Commit
        {
            GitHubUrl = "https://github.com/org/repo/commit/test",
            Id = 2,
            ProjectId = 10,
            CommitHash = "2222222222222222",
            CommitDate = sameDate
        };
        var second = new Commit
        {
            GitHubUrl = "https://github.com/org/repo/commit/test",
            Id = 3,
            ProjectId = 10,
            CommitHash = "3333333333333333",
            CommitDate = sameDate
        };
        db.Commits.AddRange(older, first, second);
        await db.SaveChangesAsync();

        using var client = _factory.CreateAuthenticatedClient(token);
        var resp = await client.PostAsJsonAsync($"/api/projects/{project.Id}/analyses", new CreateProjectAnalysisDto());
        Assert.Equal(HttpStatusCode.Accepted, resp.StatusCode);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, Converters = { new JsonStringEnumConverter() } };
        var dto = await resp.Content.ReadFromJsonAsync<AnalysisDto>(options);
        Assert.NotNull(dto);
        Assert.Equal(3, dto!.CommitId);
    }

    [Fact]
    public async Task Create_BothCommitIdAndHash_Returns400()
    {
        var (user, project, commit, token) = await SeedAsync();
        using var client = _factory.CreateAuthenticatedClient(token);

        var resp = await client.PostAsJsonAsync($"/api/projects/{project.Id}/analyses",
            new CreateProjectAnalysisDto { CommitId = commit.Id, CommitHash = "abcdef0" });
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task History_DoesNotIncludeResults()
    {
        var (user, project, commit, token) = await SeedAsync();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var analysis = new Analysis { Id = 100, CommitId = commit.Id, Status = AnalysisStatus.Completed, CreatedAt = DateTime.UtcNow };
        db.Analyses.Add(analysis);
        db.AnalysisResults.Add(new AnalysisResult { Id = 1, AnalysisId = 100, FilePath = "F.cs", LineNumber = 1, Rule = "R", Message = "M", Severity = Severity.Info, RuleId = 1 });
        await db.SaveChangesAsync();

        using var client = _factory.CreateAuthenticatedClient(token);
        var resp = await client.GetAsync($"/api/projects/{project.Id}/analyses");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var json = await resp.Content.ReadAsStringAsync();
        Assert.Contains("\"id\":100", json);
        Assert.DoesNotContain("\"results\"", json, StringComparison.OrdinalIgnoreCase);
    }
}
