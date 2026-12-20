using Moq;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Application.Interfaces;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using Xunit;

namespace NetScope.Backend.Tests.Unit;

public sealed class AnalysisComparisonServiceTests
{
    private static AnalysisService CreateService(Mock<IAnalysisRepository> analysisRepoMock)
    {
        return new AnalysisService(
            analysisRepoMock.Object,
            new Mock<ICommitRepository>().Object,
            new Mock<IRepositorySourceService>().Object,
            [],
            new Mock<IGitHubCredentialService>().Object,
            new Mock<IAnalysisLeaseGuardProvider>().Object);
    }

    [Theory]
    [InlineData(null, null, null, null)]
    [InlineData(1, null, null, null)]
    [InlineData(1, 1, null, null)]
    [InlineData(0, 2, null, null)]
    [InlineData(1, -2, null, null)]
    [InlineData(1, 2, 10, 20)]
    [InlineData(null, 2, 10, null)]
    [InlineData(null, null, 10, null)]
    [InlineData(null, null, 10, 10)]
    public async Task CompareAsync_InvalidParameterCombinations_ReturnsInvalidParameters(
        int? baseAnalysisId,
        int? targetAnalysisId,
        int? baseCommitId,
        int? targetCommitId)
    {
        var repoMock = new Mock<IAnalysisRepository>();
        var service = CreateService(repoMock);

        var result = await service.CompareAsync(1, baseAnalysisId, targetAnalysisId, baseCommitId, targetCommitId);

        Assert.Equal(AnalysisComparisonOutcome.InvalidParameters, result.Outcome);
        Assert.NotNull(result.ErrorDetail);
    }

    [Fact]
    public async Task CompareAsync_MissingOrForeignAnalysis_ReturnsNotFound()
    {
        var repoMock = new Mock<IAnalysisRepository>();
        repoMock.Setup(r => r.GetByIdForProjectAsync(10, 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Analysis?)null);

        var service = CreateService(repoMock);
        var result = await service.CompareAsync(1, baseAnalysisId: 10, targetAnalysisId: 20);

        Assert.Equal(AnalysisComparisonOutcome.NotFound, result.Outcome);
    }

    [Fact]
    public async Task CompareAsync_NoPreviousCompletedAnalysis_ReturnsNotFound()
    {
        var target = CreateAnalysis(20, 1, 102, AnalysisStatus.Completed, DateTime.UtcNow);
        var repoMock = new Mock<IAnalysisRepository>();
        repoMock.Setup(r => r.GetByIdForProjectAsync(20, 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(target);
        repoMock.Setup(r => r.GetPreviousCompletedForProjectAsync(1, target.CreatedAt, target.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Analysis?)null);

        var service = CreateService(repoMock);
        var result = await service.CompareAsync(1, targetAnalysisId: 20);

        Assert.Equal(AnalysisComparisonOutcome.NotFound, result.Outcome);
    }

    [Theory]
    [InlineData(AnalysisStatus.Pending)]
    [InlineData(AnalysisStatus.Running)]
    [InlineData(AnalysisStatus.Failed)]
    public async Task CompareAsync_NonCompletedAnalysis_ReturnsNotCompleted(AnalysisStatus nonCompletedStatus)
    {
        var baseAnalysis = CreateAnalysis(10, 1, 101, AnalysisStatus.Completed, DateTime.UtcNow.AddMinutes(-10));
        var targetAnalysis = CreateAnalysis(20, 1, 102, nonCompletedStatus, DateTime.UtcNow);

        var repoMock = new Mock<IAnalysisRepository>();
        repoMock.Setup(r => r.GetByIdForProjectAsync(10, 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(baseAnalysis);
        repoMock.Setup(r => r.GetByIdForProjectAsync(20, 1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(targetAnalysis);

        var service = CreateService(repoMock);
        var result = await service.CompareAsync(1, baseAnalysisId: 10, targetAnalysisId: 20);

        Assert.Equal(AnalysisComparisonOutcome.NotCompleted, result.Outcome);
    }

    [Fact]
    public async Task CompareAsync_TwoCompletedAnalyses_ReturnsComparisonDto()
    {
        var rule = new AnalysisRule { Id = 1, Code = "CSHARP001", AnalyzerType = AnalyzerType.CSharp, Name = "Large Class", DefaultSeverity = Severity.Warning };
        var baseAnalysis = CreateAnalysis(10, 1, 101, AnalysisStatus.Completed, DateTime.UtcNow.AddMinutes(-10),
        [
            new AnalysisResult { Id = 1, AnalysisId = 10, RuleId = 1, AnalysisRule = rule, FilePath = "src/A.cs", LineNumber = 1, Message = "m", Severity = Severity.Warning }
        ]);
        var targetAnalysis = CreateAnalysis(20, 1, 102, AnalysisStatus.Completed, DateTime.UtcNow,
        [
            new AnalysisResult { Id = 2, AnalysisId = 20, RuleId = 1, AnalysisRule = rule, FilePath = "src/A.cs", LineNumber = 1, Message = "m", Severity = Severity.Warning },
            new AnalysisResult { Id = 3, AnalysisId = 20, RuleId = 1, AnalysisRule = rule, FilePath = "src/B.cs", LineNumber = 5, Message = "m2", Severity = Severity.Error }
        ]);

        var repoMock = new Mock<IAnalysisRepository>();
        repoMock.Setup(r => r.GetByIdForProjectAsync(10, 1, It.IsAny<CancellationToken>())).ReturnsAsync(baseAnalysis);
        repoMock.Setup(r => r.GetByIdForProjectAsync(20, 1, It.IsAny<CancellationToken>())).ReturnsAsync(targetAnalysis);

        var service = CreateService(repoMock);
        var result = await service.CompareAsync(1, baseAnalysisId: 10, targetAnalysisId: 20);

        Assert.Equal(AnalysisComparisonOutcome.Success, result.Outcome);
        Assert.NotNull(result.Comparison);
        Assert.Equal(10, result.Comparison.BaseAnalysis.Id);
        Assert.Equal(20, result.Comparison.TargetAnalysis.Id);
        Assert.Equal(1, result.Comparison.Summary.AddedCount);
        Assert.Equal(0, result.Comparison.Summary.ResolvedCount);
        Assert.Equal(1, result.Comparison.Summary.UnchangedCount);
        Assert.Equal(1, result.Comparison.Summary.NetDelta);
    }

    private static Analysis CreateAnalysis(
        int id,
        int projectId,
        int commitId,
        AnalysisStatus status,
        DateTime createdAt,
        List<AnalysisResult>? results = null) => new()
    {
        Id = id,
        CommitId = commitId,
        Status = status,
        CreatedAt = createdAt,
        CompletedAt = status == AnalysisStatus.Completed ? createdAt.AddMinutes(1) : null,
        Commit = new Commit
        {
            Id = commitId,
            ProjectId = projectId,
            CommitHash = $"hash-{commitId}",
            CommitDate = createdAt.AddMinutes(-5),
            GitHubUrl = $"https://github.com/org/repo/commit/{commitId}"
        },
        Results = results ?? []
    };
}
