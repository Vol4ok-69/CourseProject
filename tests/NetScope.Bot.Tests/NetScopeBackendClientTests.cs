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

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request, cancellationToken);
    }
}
