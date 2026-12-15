using System.ComponentModel.DataAnnotations;
using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Entities;
using Moq;
using Xunit;

namespace NetScope.Backend.Tests.Unit;

public sealed class CommitServiceTests
{
    [Fact]
    public void CreateCommitDto_MissingCommitDate_FailsValidation()
    {
        var dto = new CreateCommitDto
        {
            CommitUrl = null!
        };

        var results = ValidateDto(dto);

        Assert.Contains(results, r => r.MemberNames.Contains(nameof(CreateCommitDto.CommitUrl)));
    }

    [Fact]
    public void CreateCommitDto_UnspecifiedCommitDateKind_FailsValidation()
    {
        var dto = new CreateCommitDto
        {
            CommitUrl = "   "
        };

        var results = ValidateDto(dto);

        Assert.Contains(results, r => r.MemberNames.Contains(nameof(CreateCommitDto.CommitUrl)));
    }

    [Fact]
    public async Task CreateAsync_LocalCommitDate_NormalizesToUtcBeforeSaving()
    {
        var commitRepo = new Mock<ICommitRepository>();
        var projectRepo = new Mock<IProjectRepository>();
        projectRepo.Setup(x => x.GetByIdAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Project { Id = 1, Name = "P", RepoUrl = "https://github.com/a/b", OwnerId = 1 });

        Commit? savedCommit = null;
        commitRepo.Setup(x => x.AddAsync(It.IsAny<Commit>(), It.IsAny<CancellationToken>()))
            .Callback<Commit, CancellationToken>((c, _) => savedCommit = c)
            .Returns(Task.CompletedTask);

        var localDate = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Local);
        const string fullSha = "abcdef1234567890abcdef1234567890abcdef12";

        var gitHubService = new Mock<Application.Interfaces.IGitHubService>();
        gitHubService
            .Setup(x => x.GetRepositoryInfoAsync("https://github.com/a/b", "ghp_test", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GitHubRepositoryInfoDto("api.github.com", "1", "main", fullSha, "a/b"));
        gitHubService
            .Setup(x => x.GetCommitAsync("https://github.com/a/b", "abcdef1234567", "ghp_test", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Application.Interfaces.GitHubCommitInfo(
                fullSha,
                localDate,
                Array.Empty<string>(),
                "Test commit",
                $"https://github.com/a/b/commit/{fullSha}"));

        var credentialService = new Mock<Application.Interfaces.IGitHubCredentialService>();
        credentialService
            .Setup(x => x.GetUserTokenAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync("ghp_test");

        var service = new CommitService(commitRepo.Object, projectRepo.Object, gitHubService.Object, credentialService.Object);

        var result = await service.CreateAsync(1, new CreateCommitDto
        {
            CommitUrl = "https://github.com/a/b/commit/abcdef1234567"
        });

        Assert.NotNull(result);
        Assert.NotNull(savedCommit);
        Assert.Equal(DateTimeKind.Utc, savedCommit.CommitDate.Kind);
        Assert.Equal(localDate.ToUniversalTime(), savedCommit.CommitDate);
    }

    [Theory]
    [InlineData("abcdef1234567", "abcdef1234567")]
    [InlineData("ABCDEF1234567", "abcdef1234567")]
    [InlineData("AbCdEf1234567", "abcdef1234567")]
    public async Task CreateAsync_NormalizesCommitHashToLowercaseBeforeLookupAndSave(string inputHash, string expectedHash)
    {
        var commitRepo = new Mock<ICommitRepository>();
        var projectRepo = new Mock<IProjectRepository>();
        projectRepo.Setup(x => x.GetByIdAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Project { Id = 1, Name = "P", RepoUrl = "https://github.com/a/b", OwnerId = 1 });

        Commit? savedCommit = null;
        commitRepo.Setup(x => x.AddAsync(It.IsAny<Commit>(), It.IsAny<CancellationToken>()))
            .Callback<Commit, CancellationToken>((c, _) => savedCommit = c)
            .Returns(Task.CompletedTask);

        var fullSha = expectedHash.PadRight(40, '0');
        var gitHubService = new Mock<Application.Interfaces.IGitHubService>();
        gitHubService
            .Setup(x => x.GetRepositoryInfoAsync("https://github.com/a/b", "ghp_test", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GitHubRepositoryInfoDto("api.github.com", "1", "main", fullSha, "a/b"));
        gitHubService
            .Setup(x => x.GetCommitAsync("https://github.com/a/b", expectedHash, "ghp_test", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Application.Interfaces.GitHubCommitInfo(
                fullSha,
                new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc),
                Array.Empty<string>(),
                "Test commit",
                $"https://github.com/a/b/commit/{fullSha}"));

        var credentialService = new Mock<Application.Interfaces.IGitHubCredentialService>();
        credentialService
            .Setup(x => x.GetUserTokenAsync(1, It.IsAny<CancellationToken>()))
            .ReturnsAsync("ghp_test");

        var service = new CommitService(commitRepo.Object, projectRepo.Object, gitHubService.Object, credentialService.Object);

        var result = await service.CreateAsync(1, new CreateCommitDto
        {
            CommitUrl = $"https://github.com/a/b/commit/{inputHash}"
        });

        Assert.NotNull(result);
        Assert.NotNull(savedCommit);
        Assert.Equal(fullSha, savedCommit.CommitHash);
        commitRepo.Verify(x => x.GetByHashAsync(1, fullSha, It.IsAny<CancellationToken>()), Times.Once);
    }

    private static List<ValidationResult> ValidateDto(object dto)
    {
        var context = new ValidationContext(dto);
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(dto, context, results, validateAllProperties: true);
        return results;
    }
}
