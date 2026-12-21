using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using NetScope.Bot.Api;
using NetScope.Bot.Api.Contracts;
using NetScope.Bot.Configuration;

namespace NetScope.Bot.Tests;

public sealed class NetScopeBackendClientTests
{
    [Fact]
    public async Task Client_SendsBotKeyAndBotUserIdHeadersAppropriately_AndParsesProblemDetails()
    {
        HttpRequestMessage? captured = null;
        var expectedEncoded = SelectorPath.Encode("My Proj");

        var handler = new StubHttpMessageHandler((request, _) =>
        {
            captured = request;
            if (request.RequestUri!.AbsolutePath.EndsWith($"/projects/{expectedEncoded}", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
                {
                    Content = new StringContent(
                        """{"title":"Ресурс не найден","detail":"Проект не найден.","code":"PROJECT_NOT_FOUND"}""",
                        Encoding.UTF8,
                        "application/problem+json")
                });
            }

            if (request.RequestUri.AbsolutePath.EndsWith($"/projects/{expectedEncoded}/analyses/77", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"id":77,"commitId":10,"status":"Completed","results":[]}""",
                        Encoding.UTF8,
                        "application/json")
                });
            }

            if (request.RequestUri.AbsolutePath.EndsWith("/notifications/claim", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"items":[]}""", Encoding.UTF8, "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
        });

        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("http://backend:8080/")
        };
        httpClient.DefaultRequestHeaders.Add(BotClientOptions.BotKeyHeaderName, "test-service-key");

        var client = new NetScopeBackendClient(httpClient, NullLogger<NetScopeBackendClient>.Instance);

        var projectResult = await client.GetProjectAsync(12345L, "My Proj");
        Assert.False(projectResult.IsSuccess);
        Assert.Equal("PROJECT_NOT_FOUND", projectResult.Error!.Code);
        Assert.Equal("test-service-key", captured!.Headers.GetValues(BotClientOptions.BotKeyHeaderName).Single());
        Assert.Equal("12345", captured.Headers.GetValues(BotClientOptions.BotUserIdHeaderName).Single());
        Assert.StartsWith("sel_", expectedEncoded, StringComparison.Ordinal);

        var analysisResult = await client.GetProjectAnalysisByIdAsync(12345L, "My Proj", 77);
        Assert.True(analysisResult.IsSuccess);
        Assert.Equal(77, analysisResult.Value!.Id);
        Assert.Equal(HttpMethod.Get, captured.Method);
        Assert.Equal("test-service-key", captured.Headers.GetValues(BotClientOptions.BotKeyHeaderName).Single());
        Assert.Equal("12345", captured.Headers.GetValues(BotClientOptions.BotUserIdHeaderName).Single());

        var unlinkResult = await client.UnlinkAccountAsync(12345L);
        Assert.True(unlinkResult.IsSuccess);
        Assert.Equal(HttpMethod.Delete, captured.Method);
        Assert.EndsWith("/api/integrations/bot/link", captured.RequestUri!.AbsolutePath, StringComparison.Ordinal);
        Assert.Equal("test-service-key", captured.Headers.GetValues(BotClientOptions.BotKeyHeaderName).Single());
        Assert.Equal("12345", captured.Headers.GetValues(BotClientOptions.BotUserIdHeaderName).Single());

        var claimResult = await client.ClaimNotificationsAsync(10);
        Assert.True(claimResult.IsSuccess);
        Assert.Empty(claimResult.Value!.Items!);
        Assert.Equal("test-service-key", captured.Headers.GetValues(BotClientOptions.BotKeyHeaderName).Single());
        Assert.False(captured.Headers.Contains(BotClientOptions.BotUserIdHeaderName));

        var ackResult = await client.AckNotificationAsync(42, Guid.NewGuid());
        Assert.True(ackResult.IsSuccess);
        Assert.EndsWith("/api/integrations/bot/notifications/42/ack", captured.RequestUri!.AbsolutePath, StringComparison.Ordinal);
        Assert.False(captured.Headers.Contains(BotClientOptions.BotUserIdHeaderName));
    }

    [Fact]
    public async Task Client_Stage62Endpoints_DeserializeDashboardLatestAnalysisStatusAccountAndSync()
    {
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/api/integrations/bot/dashboard/overview", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """
                        {
                          "summary": { "projectsCount": 1, "analysesCount": 2, "activeAnalysesCount": 0, "totalFindingsCount": 3, "criticalCount": 1, "errorCount": 1, "warningCount": 1, "infoCount": 0 },
                          "recentProjects": [ { "id": 7, "name": "NetScope", "latestAnalysisStatus": "Completed" } ],
                          "recentAnalyses": []
                        }
                        """,
                        Encoding.UTF8,
                        "application/json")
                });
            }

            if (path.EndsWith("/api/integrations/bot/account", StringComparison.Ordinal) ||
                path.EndsWith("/api/integrations/bot/account/notifications", StringComparison.Ordinal))
            {
                var enabled = request.Method == HttpMethod.Get ? "true" : "false";
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        $$"""{"isLinked":true,"isNotificationsEnabled":{{enabled}}}""",
                        Encoding.UTF8,
                        "application/json")
                });
            }

            if (path.EndsWith("/api/integrations/bot/projects/7/sync", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"added":3,"skipped":2,"alreadyCurrent":false}""",
                        Encoding.UTF8,
                        "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://backend:8080/") };
        httpClient.DefaultRequestHeaders.Add(BotClientOptions.BotKeyHeaderName, "test-service-key");
        var client = new NetScopeBackendClient(httpClient, NullLogger<NetScopeBackendClient>.Instance);

        var dash = await client.GetDashboardOverviewAsync(101);
        Assert.True(dash.IsSuccess);
        Assert.Equal(AnalysisStatus.Completed, dash.Value!.RecentProjects!.Single().LatestAnalysisStatus!.Value);

        var account = await client.GetAccountStatusAsync(101);
        Assert.True(account.IsSuccess);
        Assert.True(account.Value!.IsNotificationsEnabled);

        var updated = await client.UpdateNotificationsAsync(101, false);
        Assert.True(updated.IsSuccess);
        Assert.False(updated.Value!.IsNotificationsEnabled);

        var sync = await client.SyncProjectAsync(101, "7");
        Assert.True(sync.IsSuccess);
        Assert.Equal(3, sync.Value!.Added);
        Assert.Equal(2, sync.Value.Skipped);
        Assert.False(sync.Value.AlreadyCurrent);
    }

    [Fact]
    public async Task CompareProjectAnalysesAsync_BuildsExpectedRouteAndParsesDto()
    {
        string? capturedPath = null;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            capturedPath = request.RequestUri?.PathAndQuery;
            const string json = """
                {
                  "baseAnalysis": { "id": 10, "commitId": 1, "commitHash": "aaaa1111", "findingsCount": 1 },
                  "targetAnalysis": { "id": 12, "commitId": 2, "commitHash": "bbbb2222", "findingsCount": 2 },
                  "summary": { "baseTotalCount": 1, "targetTotalCount": 2, "addedCount": 1, "resolvedCount": 0, "unchangedCount": 1, "netDelta": 1 },
                  "added": [], "resolved": [], "unchanged": []
                }
                """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            });
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://backend:8080/") };
        httpClient.DefaultRequestHeaders.Add(BotClientOptions.BotKeyHeaderName, "test-service-key");
        var client = new NetScopeBackendClient(httpClient, NullLogger<NetScopeBackendClient>.Instance);

        var result = await client.CompareProjectAnalysesAsync(101, "7", baseAnalysisId: 10, targetAnalysisId: 12);

        Assert.True(result.IsSuccess);
        Assert.Equal("/api/integrations/bot/projects/7/analyses/compare?baseAnalysisId=10&targetAnalysisId=12", capturedPath);
        Assert.Equal(10, result.Value!.BaseAnalysis!.Id);
        Assert.Equal(12, result.Value.TargetAnalysis!.Id);
        Assert.Equal(1, result.Value.Summary!.NetDelta);
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request, cancellationToken);
    }
}
