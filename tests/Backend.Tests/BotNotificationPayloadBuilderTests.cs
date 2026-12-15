using System.Text.Json;
using NetScope.Backend.Application.Services;
using NetScope.Backend.Domain.Entities;
using NetScope.Backend.Domain.Enums;
using Xunit;

namespace NetScope.Backend.Tests;

public sealed class BotNotificationPayloadBuilderTests
{
    [Fact]
    public void BuildCompletedPayload_SerializesExpectedSchemaAndSeverityCounts()
    {
        var completedAt = new DateTime(2026, 12, 13, 12, 30, 0, DateTimeKind.Utc);
        var results = new List<AnalysisResult>
        {
            new() { Severity = Severity.Critical },
            new() { Severity = Severity.Error },
            new() { Severity = Severity.Error },
            new() { Severity = Severity.Warning },
            new() { Severity = Severity.Info }
        };

        var json = BotNotificationPayloadBuilder.BuildCompletedPayload(
            analysisId: 42,
            commitId: 15,
            commitHash: "0123456789abcdef",
            projectId: 7,
            projectName: "NetScopeCore",
            completedAtUtc: completedAt,
            results: results);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(42, root.GetProperty("analysisId").GetInt32());
        Assert.Equal(15, root.GetProperty("commitId").GetInt32());
        Assert.Equal("0123456789abcdef", root.GetProperty("commitHash").GetString());
        Assert.Equal(7, root.GetProperty("projectId").GetInt32());
        Assert.Equal("NetScopeCore", root.GetProperty("projectName").GetString());
        Assert.Equal("Completed", root.GetProperty("status").GetString());
        Assert.Equal(completedAt, root.GetProperty("completedAt").GetDateTime());

        var summary = root.GetProperty("summary");
        Assert.Equal(5, summary.GetProperty("totalFindings").GetInt32());
        Assert.Equal(1, summary.GetProperty("criticalCount").GetInt32());
        Assert.Equal(2, summary.GetProperty("errorCount").GetInt32());
        Assert.Equal(1, summary.GetProperty("warningCount").GetInt32());
        Assert.Equal(1, summary.GetProperty("infoCount").GetInt32());
    }

    [Fact]
    public void BuildFailedPayload_SanitizesSensitiveErrorsAndPaths()
    {
        var completedAt = new DateTime(2026, 12, 13, 12, 35, 0, DateTimeKind.Utc);

        var patPayload = BotNotificationPayloadBuilder.BuildFailedPayload(
            43,
            16,
            "fedcba9876543210",
            8,
            "SecureRepo",
            completedAt,
            "GitHub error using token ghp_SuperSecret123456 at Host=192.168.1.50;Password=admin\n   at Service.Run()");

        using (var patDoc = JsonDocument.Parse(patPayload))
        {
            var root = patDoc.RootElement;
            Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
            Assert.Equal("Failed", root.GetProperty("status").GetString());
            var err = root.GetProperty("errorMessage").GetString();
            Assert.NotNull(err);
            Assert.DoesNotContain("ghp_SuperSecret", err, StringComparison.Ordinal);
            Assert.DoesNotContain("192.168.1.50", err, StringComparison.Ordinal);
            Assert.DoesNotContain("Password=admin", err, StringComparison.Ordinal);
            Assert.DoesNotContain("Service.Run", err, StringComparison.Ordinal);
        }

        var pathPayload = BotNotificationPayloadBuilder.BuildFailedPayload(
            44,
            17,
            "abcdef01",
            9,
            "PathRepo",
            completedAt,
            @"Unable to inspect C:\Users\ivank\secret\AppDbContext.cs");

        using var pathDoc = JsonDocument.Parse(pathPayload);
        var pathErr = pathDoc.RootElement.GetProperty("errorMessage").GetString();
        Assert.NotNull(pathErr);
        Assert.DoesNotContain(@"C:\Users\ivank", pathErr, StringComparison.Ordinal);
        Assert.Contains("AppDbContext.cs", pathErr, StringComparison.Ordinal);
    }

    [Fact]
    public void BotErrorSanitizer_RedactsJwtAndPrivateIp()
    {
        var jwtErr = BotErrorSanitizer.Sanitize("Token failed: eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIxMjMifQ.signature1234");
        Assert.NotNull(jwtErr);
        Assert.DoesNotContain("eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9", jwtErr, StringComparison.Ordinal);
        Assert.Contains("[JWT_REDACTED]", jwtErr, StringComparison.Ordinal);

        var ipErr = BotErrorSanitizer.Sanitize("Failed to connect to 10.24.0.15 internal endpoint");
        Assert.Equal(BotErrorSanitizer.RedactedSensitiveErrorMessage, ipErr);
    }
}
