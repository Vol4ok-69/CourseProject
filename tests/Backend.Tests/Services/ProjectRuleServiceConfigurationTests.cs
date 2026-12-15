using NetScope.Backend.Application.DTOs;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using Moq;
using System.Text.Json;
using Xunit;

namespace NetScope.Backend.Tests.Services;

public class ProjectRuleServiceConfigurationTests
{
    private static AnalysisRule CreateCSharp001Rule() => new()
    {
        Id = 1,
        Code = "CSHARP001",
        Name = "Large Class",
        Description = "Class is too large",
        AnalyzerType = AnalyzerType.CSharp,
        DefaultSeverity = Severity.Warning,
        IsActive = true
    };

    [Fact]
    public async Task UpdateProjectRuleAsync_SavesAndPreservesSeverityAndConfigOnSimpleToggle()
    {
        var rule = CreateCSharp001Rule();
        ProjectRuleSetting? storedSetting = null;

        var repoMock = new Mock<IProjectRuleRepository>();
        repoMock.Setup(r => r.GetRuleByIdAsync(rule.Id, It.IsAny<CancellationToken>())).ReturnsAsync(rule);
        repoMock.Setup(r => r.GetSettingAsync(10, rule.Id, It.IsAny<CancellationToken>())).ReturnsAsync(() => storedSetting);
        repoMock.Setup(r => r.AddSettingAsync(It.IsAny<ProjectRuleSetting>(), It.IsAny<CancellationToken>()))
            .Callback<ProjectRuleSetting, CancellationToken>((s, _) => storedSetting = s)
            .Returns(Task.CompletedTask);
        repoMock.Setup(r => r.UpdateSettingAsync(It.IsAny<ProjectRuleSetting>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var service = new ProjectRuleService(repoMock.Object);

        // 1. Задаём SeverityOverride и Configuration
        var setResult = await service.UpdateProjectRuleAsync(
            10,
            rule.Id,
            new UpdateProjectRuleDto
            {
                IsEnabled = true,
                SeverityOverride = Severity.Error,
                Configuration = JsonSerializer.SerializeToElement(new { maxLines = 1200 })
            });

        Assert.False(setResult.IsValidationFailed);
        Assert.NotNull(setResult.Rule);
        Assert.Equal(Severity.Error, setResult.Rule!.SeverityOverride);
        Assert.Equal(Severity.Error, setResult.Rule.EffectiveSeverity);
        Assert.Equal(1200, setResult.Rule.EffectiveConfiguration!.Value.GetProperty("maxLines").GetInt32());

        // 2. Простое переключение IsEnabled не должно затирать настройки
        var toggleResult = await service.UpdateProjectRuleAsync(
            10,
            rule.Id,
            new UpdateProjectRuleDto { IsEnabled = false });

        Assert.NotNull(toggleResult.Rule);
        Assert.False(toggleResult.Rule!.IsEnabled);
        Assert.Equal(Severity.Error, toggleResult.Rule.SeverityOverride);
        Assert.Equal(1200, toggleResult.Rule.EffectiveConfiguration!.Value.GetProperty("maxLines").GetInt32());

        // 3. Явный сброс очищает оба поля
        var resetResult = await service.UpdateProjectRuleAsync(
            10,
            rule.Id,
            new UpdateProjectRuleDto
            {
                IsEnabled = true,
                ResetSeverityOverride = true,
                ResetConfiguration = true
            });

        Assert.NotNull(resetResult.Rule);
        Assert.Null(resetResult.Rule!.SeverityOverride);
        Assert.Equal(Severity.Warning, resetResult.Rule.EffectiveSeverity);
        Assert.Null(resetResult.Rule.Configuration);
        Assert.Equal(800, resetResult.Rule.EffectiveConfiguration!.Value.GetProperty("maxLines").GetInt32());
    }

    [Fact]
    public async Task UpdateProjectRuleAsync_ReturnsValidationFailureForInvalidConfiguration()
    {
        var rule = CreateCSharp001Rule();
        var repoMock = new Mock<IProjectRuleRepository>();
        repoMock.Setup(r => r.GetRuleByIdAsync(rule.Id, It.IsAny<CancellationToken>())).ReturnsAsync(rule);

        var service = new ProjectRuleService(repoMock.Object);

        var result = await service.UpdateProjectRuleAsync(
            10,
            rule.Id,
            new UpdateProjectRuleDto
            {
                IsEnabled = true,
                Configuration = JsonSerializer.SerializeToElement(new { maxLines = 5 })
            });

        Assert.True(result.IsValidationFailed);
        Assert.True(result.ValidationErrors.ContainsKey("configuration.maxLines"));
    }
}
