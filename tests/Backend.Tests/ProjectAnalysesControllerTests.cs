using NetScope.Backend.Api.Common;
using NetScope.Backend.Api.Controllers;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Application.Services;
using NetScope.Analyzers.DatabaseAnalyzer.Runner;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using System.Security.Claims;
using Xunit;

namespace NetScope.Backend.Tests;

public sealed class ProjectAnalysesControllerTests
{
    private static (ProjectAnalysesController Controller, Mock<IAnalysisRepository> AnalysisRepo, Mock<ICommitRepository> CommitRepo, Mock<IProjectRepository> ProjectRepo) CreateController(int? userId = 1, bool isAdmin = false)
    {
        var analysisRepo = new Mock<IAnalysisRepository>();
        var commitRepo = new Mock<ICommitRepository>();
        var projectRepo = new Mock<IProjectRepository>();
        var sourceService = new Mock<Application.Interfaces.IRepositorySourceService>();

        var analysisService = new AnalysisService(analysisRepo.Object, commitRepo.Object, sourceService.Object, [], Mock.Of<Application.Interfaces.IGitHubCredentialService>(), new InMemoryAnalysisLeaseGuardProvider());
        var projectService = new ProjectService(projectRepo.Object);
        var commitService = new CommitService(commitRepo.Object, projectRepo.Object);

        var controller = new ProjectAnalysesController(analysisService, commitService, projectService);

        var claims = new List<Claim>();
        if (userId.HasValue)
        {
            claims.Add(new(ClaimTypes.NameIdentifier, userId.Value.ToString()));
            claims.Add(new(ClaimTypes.Name, "testuser"));
            claims.Add(new(ClaimTypes.Role, isAdmin ? "Admin" : "User"));
        }

        var identity = new ClaimsIdentity(claims, userId.HasValue ? "TestAuth" : null);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };

        return (controller, analysisRepo, commitRepo, projectRepo);
    }

    [Fact]
    public async Task GetByProjectId_Success_ReturnsPagedSummary()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);

        var analyses = new List<Analysis>
        {
            new() { Id = 2, CommitId = 20, Status = AnalysisStatus.Completed, CreatedAt = DateTime.UtcNow, Commit = new Commit
        {
            GitHubUrl = "https://github.com/org/repo/commit/test", Id = 20, ProjectId = 10, CommitHash = "abcdef0", CommitDate = DateTime.UtcNow } },
        };
        analysisRepo.Setup(x => x.GetByProjectIdAsync(10, 1, 20, It.IsAny<CancellationToken>())).ReturnsAsync((analyses, 1));

        var result = await controller.GetByProjectId("10", 1, 20, CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var paged = Assert.IsType<PagedResultDto<AnalysisSummaryDto>>(ok.Value);
        Assert.Single(paged.Items);
        Assert.Equal("abcdef0", paged.Items[0].CommitHash);
    }

    [Fact]
    public async Task GetByProjectId_EmptyHistory_ReturnsEmpty()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);
        analysisRepo.Setup(x => x.GetByProjectIdAsync(10, 1, 20, It.IsAny<CancellationToken>())).ReturnsAsync((new List<Analysis>(), 0));

        var result = await controller.GetByProjectId("10", 1, 20, CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var paged = Assert.IsType<PagedResultDto<AnalysisSummaryDto>>(ok.Value);
        Assert.Empty(paged.Items);
        Assert.Equal(0, paged.TotalCount);
    }

    [Fact]
    public async Task GetByProjectId_NonOwner_Returns403()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 2);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);

        var result = await controller.GetByProjectId("10", 1, 20, CancellationToken.None);
        var forbid = Assert.IsType<ObjectResult>(result.Result); Assert.Equal(StatusCodes.Status403Forbidden, forbid.StatusCode);
        analysisRepo.Verify(x => x.GetByProjectIdAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByProjectId_MissingProject_Returns404()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync((Project?)null);

        var result = await controller.GetByProjectId("10", 1, 20, CancellationToken.None);
        var notFound = Assert.IsType<ObjectResult>(result.Result); Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task GetByProjectId_MissingUserId_Returns401()
    {
        var (controller, _, _, _) = CreateController(userId: null);
        var result = await controller.GetByProjectId("10", 1, 20, CancellationToken.None);
        Assert.IsType<UnauthorizedResult>(result.Result);
    }

    [Fact]
    public async Task GetByProjectId_Admin_CanAccessForeignProject()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 99, isAdmin: true);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);
        analysisRepo.Setup(x => x.GetByProjectIdAsync(10, 1, 20, It.IsAny<CancellationToken>())).ReturnsAsync((new List<Analysis>(), 0));

        var result = await controller.GetByProjectId("10", 1, 20, CancellationToken.None);
        Assert.IsType<OkObjectResult>(result.Result);
    }

    [Fact]
    public async Task GetLatest_Success_ReturnsAnalysisWithResults()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);

        var analysis = new Analysis
        {
            Id = 50,
            CommitId = 20,
            Status = AnalysisStatus.Completed,
            CreatedAt = DateTime.UtcNow,
            Results = [new AnalysisResult { Id = 1, FilePath = "F.cs", LineNumber = 1, Rule = "R", Message = "M", Severity = Severity.Info, RuleId = 1, AnalysisRule = new Domain.Entities.AnalysisRule { Id = 1, Code = "CSHARP001", Name = "Large Class", AnalyzerType = AnalyzerType.CSharp, DefaultSeverity = Severity.Warning } }]
        };
        analysisRepo.Setup(x => x.GetLatestByProjectIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(analysis);

        var result = await controller.GetLatest("10", CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<AnalysisDto>(ok.Value);
        Assert.Single(dto.Results);
    }

    [Fact]
    public async Task GetLatest_NoAnalyses_Returns404ProblemDetails()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);
        analysisRepo.Setup(x => x.GetLatestByProjectIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync((Analysis?)null);

        var result = await controller.GetLatest("10", CancellationToken.None);
        var obj = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status404NotFound, obj.StatusCode);
    }

    [Fact]
    public async Task GetById_Success_ReturnsAnalysis()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);

        var analysis = new Analysis { Id = 50, CommitId = 20, Status = AnalysisStatus.Completed, CreatedAt = DateTime.UtcNow, Results = [] };
        analysisRepo.Setup(x => x.GetByIdForProjectAsync(50, 10, It.IsAny<CancellationToken>())).ReturnsAsync(analysis);

        var result = await controller.GetById("10", 50, CancellationToken.None);
        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var dto = Assert.IsType<AnalysisDto>(ok.Value);
        Assert.Equal(50, dto.Id);
    }

    [Fact]
    public async Task GetById_AnalysisFromAnotherProject_Returns404()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);
        analysisRepo.Setup(x => x.GetByIdForProjectAsync(50, 10, It.IsAny<CancellationToken>())).ReturnsAsync((Analysis?)null);

        var result = await controller.GetById("10", 50, CancellationToken.None);
        Assert.IsType<NotFoundResult>(result.Result);
    }

    [Fact]
    public async Task Create_ByCommitId_Success_Returns202()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        var commit = new Commit
        {
            GitHubUrl = "https://github.com/org/repo/commit/test", Id = 20, ProjectId = 10, CommitHash = "c123" };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);
        commitRepo.Setup(x => x.GetByIdAsync(20, It.IsAny<CancellationToken>())).ReturnsAsync(commit);
        commitRepo.Setup(x => x.GetByIdForProjectAsync(10, 20, It.IsAny<CancellationToken>())).ReturnsAsync(commit);
        commitRepo.Setup(x => x.GetByIdForProjectAsync(10, 20, It.IsAny<CancellationToken>())).ReturnsAsync(commit);
        analysisRepo.Setup(x => x.AddAsync(It.IsAny<Analysis>(), It.IsAny<CancellationToken>()))
            .Callback<Analysis, CancellationToken>((a, _) => a.Id = 300)
            .Returns(Task.CompletedTask);

        var dto = new CreateProjectAnalysisDto { CommitId = 20 };
        var result = await controller.Create("10", dto, CancellationToken.None);
        var accepted = Assert.IsType<AcceptedAtActionResult>(result.Result);
        Assert.Equal(StatusCodes.Status202Accepted, accepted.StatusCode);
    }

    [Fact]
    public async Task Create_ByHash_ExactMatch_UsesCommit()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        var commit = new Commit
        {
            GitHubUrl = "https://github.com/org/repo/commit/test", Id = 20, ProjectId = 10, CommitHash = "abcdef0123456789" };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);
        commitRepo.Setup(x => x.FindByHashPrefixAsync(10, "ABCDEF0123456789", 2, It.IsAny<CancellationToken>())).ReturnsAsync([commit]);
        commitRepo.Setup(x => x.GetByIdAsync(20, It.IsAny<CancellationToken>())).ReturnsAsync(commit);
        commitRepo.Setup(x => x.GetByIdForProjectAsync(10, 20, It.IsAny<CancellationToken>())).ReturnsAsync(commit);
        commitRepo.Setup(x => x.GetByIdForProjectAsync(10, 20, It.IsAny<CancellationToken>())).ReturnsAsync(commit);
        analysisRepo.Setup(x => x.AddAsync(It.IsAny<Analysis>(), It.IsAny<CancellationToken>()))
            .Callback<Analysis, CancellationToken>((a, _) => a.Id = 300)
            .Returns(Task.CompletedTask);

        var dto = new CreateProjectAnalysisDto { CommitHash = "ABCDEF0123456789" };
        var result = await controller.Create("10", dto, CancellationToken.None);
        var accepted = Assert.IsType<AcceptedAtActionResult>(result.Result);
        Assert.Equal(20, ((AnalysisDto)accepted.Value!).CommitId);
    }

    [Fact]
    public async Task Create_ByPrefix_SingleCandidate_UsesCommit()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        var commit = new Commit
        {
            GitHubUrl = "https://github.com/org/repo/commit/test", Id = 20, ProjectId = 10, CommitHash = "abcdef0123456789" };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);
        commitRepo.Setup(x => x.GetByHashAsync(10, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((Commit?)null);
        commitRepo.Setup(x => x.FindByHashPrefixAsync(10, "abcdef0", 2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Commit> { commit });
        commitRepo.Setup(x => x.GetByIdAsync(20, It.IsAny<CancellationToken>())).ReturnsAsync(commit);
        commitRepo.Setup(x => x.GetByIdForProjectAsync(10, 20, It.IsAny<CancellationToken>())).ReturnsAsync(commit);
        commitRepo.Setup(x => x.GetByIdForProjectAsync(10, 20, It.IsAny<CancellationToken>())).ReturnsAsync(commit);
        analysisRepo.Setup(x => x.AddAsync(It.IsAny<Analysis>(), It.IsAny<CancellationToken>()))
            .Callback<Analysis, CancellationToken>((a, _) => a.Id = 300)
            .Returns(Task.CompletedTask);

        var dto = new CreateProjectAnalysisDto { CommitHash = "abcdef0" };
        var result = await controller.Create("10", dto, CancellationToken.None);
        var accepted = Assert.IsType<AcceptedAtActionResult>(result.Result);
        Assert.Equal(20, ((AnalysisDto)accepted.Value!).CommitId);
    }

    [Fact]
    public async Task Create_ByAmbiguousPrefix_Returns409()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);
        commitRepo.Setup(x => x.GetByHashAsync(10, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((Commit?)null);
        commitRepo.Setup(x => x.FindByHashPrefixAsync(10, It.IsAny<string>(), 2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Commit> { new() { Id = 1, ProjectId = 10 }, new() { Id = 2, ProjectId = 10 } });

        var dto = new CreateProjectAnalysisDto { CommitHash = "abc1234" };
        var result = await controller.Create("10", dto, CancellationToken.None);
        var obj = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status409Conflict, obj.StatusCode);
        var problem = Assert.IsType<ProblemDetails>(obj.Value);
        Assert.Equal(ApiErrorCodes.CommitHashAmbiguous, problem.Extensions["code"]?.ToString());
    }

    [Fact]
    public async Task Create_UnknownHash_Returns404()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);
        commitRepo.Setup(x => x.GetByHashAsync(10, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((Commit?)null);
        commitRepo.Setup(x => x.FindByHashPrefixAsync(10, It.IsAny<string>(), 2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Commit>());

        var dto = new CreateProjectAnalysisDto { CommitHash = "deadbeef" };
        var result = await controller.Create("10", dto, CancellationToken.None);
        var notFound = Assert.IsType<ObjectResult>(result.Result); Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
        commitRepo.Verify(x => x.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_NoCommits_Returns404NoCommitsCode()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);
        commitRepo.Setup(x => x.GetLatestByProjectIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync((Commit?)null);

        var dto = new CreateProjectAnalysisDto();
        var result = await controller.Create("10", dto, CancellationToken.None);
        var obj = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status404NotFound, obj.StatusCode);
        var problem = Assert.IsType<ProblemDetails>(obj.Value);
        Assert.Equal(ApiErrorCodes.NoCommitsInProject, problem.Extensions["code"]?.ToString());
    }

    [Fact]
    public async Task Create_CommitFromAnotherProject_Returns404()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        var foreignCommit = new Commit
        {
            GitHubUrl = "https://github.com/org/repo/commit/test", Id = 20, ProjectId = 999, CommitHash = "c123" };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);
        commitRepo.Setup(x => x.GetByIdAsync(20, It.IsAny<CancellationToken>())).ReturnsAsync(foreignCommit);

        var dto = new CreateProjectAnalysisDto { CommitId = 20 };
        var result = await controller.Create("10", dto, CancellationToken.None);
        var notFound = Assert.IsType<ObjectResult>(result.Result); Assert.Equal(StatusCodes.Status404NotFound, notFound.StatusCode);
    }

    [Fact]
    public async Task Create_NonOwner_Returns403()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 2);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);

        var dto = new CreateProjectAnalysisDto { CommitId = 20 };
        var result = await controller.Create("10", dto, CancellationToken.None);
        var forbid = Assert.IsType<ObjectResult>(result.Result); Assert.Equal(StatusCodes.Status403Forbidden, forbid.StatusCode);
        commitRepo.Verify(x => x.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_InvalidUserId_Returns401()
    {
        var (controller, _, _, _) = CreateController(userId: null);
        var dto = new CreateProjectAnalysisDto();
        var result = await controller.Create("10", dto, CancellationToken.None);
        Assert.IsType<UnauthorizedResult>(result.Result);
    }

    [Fact]
    public async Task Create_AlreadyQueued_Returns409()
    {
        var (controller, analysisRepo, commitRepo, projectRepo) = CreateController(userId: 1);
        var project = new Project { Id = 10, Name = "P", RepoUrl = "url", OwnerId = 1 };
        var commit = new Commit
        {
            GitHubUrl = "https://github.com/org/repo/commit/test", Id = 20, ProjectId = 10, CommitHash = "c123" };
        projectRepo.Setup(x => x.GetByIdAsync(10, It.IsAny<CancellationToken>())).ReturnsAsync(project);
        commitRepo.Setup(x => x.GetByIdAsync(20, It.IsAny<CancellationToken>())).ReturnsAsync(commit);
        commitRepo.Setup(x => x.GetByIdForProjectAsync(10, 20, It.IsAny<CancellationToken>())).ReturnsAsync(commit);

        var txMock = new Mock<IAnalysisRepositoryTransaction>();
        txMock.Setup(x => x.DisposeAsync()).Returns(ValueTask.CompletedTask);
        analysisRepo.Setup(x => x.BeginEnqueueTransactionAsync(20, It.IsAny<CancellationToken>())).ReturnsAsync(txMock.Object);
        analysisRepo.Setup(x => x.HasActiveAnalysisAsync(20, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var dto = new CreateProjectAnalysisDto { CommitId = 20 };
        var result = await controller.Create("10", dto, CancellationToken.None);
        var obj = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status409Conflict, obj.StatusCode);
    }
}
