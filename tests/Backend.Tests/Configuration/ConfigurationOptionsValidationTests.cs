using NetScope.Backend.Api.Common;
using NetScope.Backend.Application.Configuration;
using Xunit;

namespace NetScope.Backend.Tests.Configuration;

public sealed class ConfigurationOptionsValidationTests
{
    [Fact]
    public void AnalysisQueueOptions_Defaults_AreValid()
    {
        var options = AnalysisQueueOptions.CreateAndValidate();

        Assert.Equal(120, options.LeaseDurationSeconds);
        Assert.Equal(2, options.PollingDelaySeconds);
        Assert.Equal(5, options.ErrorRetryDelaySeconds);
        Assert.Equal(60, options.CleanupIntervalSeconds);
        Assert.Equal(15, options.CleanupInitialDelaySeconds);
        Assert.Equal(30, options.CriticalOperationTimeoutSeconds);
        Assert.Equal(3, options.DefaultMaxAttempts);
        Assert.Equal(10, options.RetryBaseDelaySeconds);
        Assert.Equal(300, options.RetryMaxDelaySeconds);
        Assert.Equal(15, options.RetryMaxRateLimitWaitMinutes);
    }

    [Theory]
    [InlineData(14)]
    [InlineData(3601)]
    public void AnalysisQueueOptions_InvalidLeaseDuration_Throws(int leaseDurationSeconds)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            AnalysisQueueOptions.CreateAndValidate(leaseDurationSeconds: leaseDurationSeconds));
        Assert.Contains("AnalysisQueue:LeaseDurationSeconds", ex.Message);
    }

    [Fact]
    public void AnalysisQueueOptions_RetryMaxLessThanBase_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            AnalysisQueueOptions.CreateAndValidate(
                retryBaseDelaySeconds: 60,
                retryMaxDelaySeconds: 30));
        Assert.Contains("AnalysisQueue:RetryMaxDelaySeconds", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public void AnalysisQueueOptions_InvalidMaxAttempts_Throws(int defaultMaxAttempts)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            AnalysisQueueOptions.CreateAndValidate(defaultMaxAttempts: defaultMaxAttempts));
        Assert.Contains("AnalysisQueue:DefaultMaxAttempts", ex.Message);
    }

    [Fact]
    public void RepositorySourceOptions_DefaultsAndNormalization_Work()
    {
        var options = RepositorySourceOptions.CreateAndValidate(storagePath: "  /tmp/netscope-analyses  ");

        Assert.Equal(50L * 1024 * 1024, options.MaxArchiveSizeBytes);
        Assert.Equal(50L * 1024 * 1024, options.MaxSingleFileSizeBytes);
        Assert.Equal(250L * 1024 * 1024, options.MaxTotalExtractedSizeBytes);
        Assert.Equal(10_000, options.MaxFileCount);
        Assert.Equal("/tmp/netscope-analyses", options.StoragePath);
    }

    [Fact]
    public void RepositorySourceOptions_TotalSmallerThanSingle_Throws()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            RepositorySourceOptions.CreateAndValidate(
                maxSingleFileSizeBytes: 20L * 1024 * 1024,
                maxTotalExtractedSizeBytes: 10L * 1024 * 1024));
        Assert.Contains("RepositorySource:MaxTotalExtractedSizeBytes", ex.Message);
    }

    [Theory]
    [InlineData(99)]
    [InlineData(500_001)]
    public void RepositorySourceOptions_InvalidMaxFileCount_Throws(int maxFileCount)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            RepositorySourceOptions.CreateAndValidate(maxFileCount: maxFileCount));
        Assert.Contains("RepositorySource:MaxFileCount", ex.Message);
    }

    [Fact]
    public void DatabaseAnalyzerOptions_Defaults_AreValid()
    {
        var options = DatabaseAnalyzerOptions.CreateAndValidate();

        Assert.Equal("netscope-database-analyzer:latest", options.Image);
        Assert.Equal(60, options.ContainerTimeoutSeconds);
        Assert.Equal("512m", options.MemoryLimit);
        Assert.Equal("1.0", options.CpuLimit);
        Assert.Equal(64, options.PidsLimit);
        Assert.Equal(10L * 1024 * 1024, options.MaxOutputFileSizeBytes);
    }

    [Fact]
    public void DatabaseAnalyzerOptions_InvalidValues_Throw()
    {
        Assert.Contains(
            "DatabaseAnalyzer:Image",
            Assert.Throws<InvalidOperationException>(() => DatabaseAnalyzerOptions.CreateAndValidate(image: "   ")).Message);

        Assert.Contains(
            "DatabaseAnalyzer:ContainerTimeoutSeconds",
            Assert.Throws<InvalidOperationException>(() => DatabaseAnalyzerOptions.CreateAndValidate(containerTimeoutSeconds: 4)).Message);

        Assert.Contains(
            "DatabaseAnalyzer:MemoryLimit",
            Assert.Throws<InvalidOperationException>(() => DatabaseAnalyzerOptions.CreateAndValidate(memoryLimit: "512mb")).Message);

        Assert.Contains(
            "DatabaseAnalyzer:CpuLimit",
            Assert.Throws<InvalidOperationException>(() => DatabaseAnalyzerOptions.CreateAndValidate(cpuLimit: "0")).Message);

        Assert.Contains(
            "DatabaseAnalyzer:PidsLimit",
            Assert.Throws<InvalidOperationException>(() => DatabaseAnalyzerOptions.CreateAndValidate(pidsLimit: 8)).Message);

        Assert.Contains(
            "DatabaseAnalyzer:MaxOutputFileSizeBytes",
            Assert.Throws<InvalidOperationException>(() => DatabaseAnalyzerOptions.CreateAndValidate(maxOutputFileSizeBytes: 512)).Message);
    }

    [Fact]
    public void RateLimitingOptions_Defaults_AreValid()
    {
        var options = RateLimitingOptions.CreateAndValidate();

        Assert.Equal(10, options.AuthTokenLimit);
        Assert.Equal(1, options.AuthTokensPerPeriod);
        Assert.Equal(1, options.AuthReplenishmentPeriodSeconds);
        Assert.Equal(60, options.BotTokenLimit);
        Assert.Equal(10, options.BotTokensPerPeriod);
        Assert.Equal(1, options.BotReplenishmentPeriodSeconds);
    }

    [Fact]
    public void RateLimitingOptions_InvalidValues_Throw()
    {
        Assert.Contains(
            "RateLimiting:AuthTokenLimit",
            Assert.Throws<InvalidOperationException>(() => RateLimitingOptions.CreateAndValidate(authTokenLimit: 0)).Message);

        Assert.Contains(
            "RateLimiting:BotTokensPerPeriod",
            Assert.Throws<InvalidOperationException>(() => RateLimitingOptions.CreateAndValidate(botTokensPerPeriod: 10001)).Message);
    }
}
