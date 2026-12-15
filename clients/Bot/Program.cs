using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetScope.Bot.Api;
using NetScope.Bot.Commands;
using NetScope.Bot.Configuration;
using NetScope.Bot.Outbox;
using NetScope.Bot.Telegram;
using Telegram.Bot;

var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
try { Console.OutputEncoding = utf8NoBom; } catch (IOException) { }
try { Console.InputEncoding = utf8NoBom; } catch (IOException) { }

var builder = Host.CreateApplicationBuilder(args);

var botOptions = BotClientOptions.CreateAndValidate(
    telegramBotToken: FirstNonWhiteSpace(builder.Configuration["Telegram:BotToken"], builder.Configuration["TELEGRAM_BOT_TOKEN"]),
    backendBaseUrl: FirstNonWhiteSpace(builder.Configuration["Backend:BaseUrl"], builder.Configuration["BOT_BACKEND_URL"]),
    backendApiKey: FirstNonWhiteSpace(builder.Configuration["Backend:ApiKey"], builder.Configuration["BOT_API_KEY"]),
    requestTimeoutSeconds: builder.Configuration.GetValue<int?>("Backend:RequestTimeoutSeconds")
        ?? builder.Configuration.GetValue<int?>("BOT_REQUEST_TIMEOUT_SECONDS"),
    outboxPollIntervalSeconds: builder.Configuration.GetValue<int?>("Outbox:PollIntervalSeconds")
        ?? builder.Configuration.GetValue<int?>("BOT_OUTBOX_POLL_INTERVAL_SECONDS"),
    outboxBatchSize: builder.Configuration.GetValue<int?>("Outbox:BatchSize")
        ?? builder.Configuration.GetValue<int?>("BOT_OUTBOX_BATCH_SIZE"));

builder.Services.AddSingleton(botOptions);

builder.Services.AddHttpClient<INetScopeBackendClient, NetScopeBackendClient>(client =>
{
    client.BaseAddress = botOptions.BackendBaseUrl;
    client.Timeout = TimeSpan.FromSeconds(botOptions.RequestTimeoutSeconds);
    client.DefaultRequestHeaders.Add(BotClientOptions.BotKeyHeaderName, botOptions.BackendApiKey);
})
.ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
{
    PooledConnectionLifetime = TimeSpan.FromMinutes(2)
})
.SetHandlerLifetime(Timeout.InfiniteTimeSpan);

builder.Services.AddSingleton<ITelegramBotClient>(_ => new TelegramBotClient(botOptions.TelegramBotToken));
builder.Services.AddSingleton<ITelegramMessageSender, TelegramMessageSender>();
builder.Services.AddSingleton<BotCommandHandler>();

builder.Services.AddHostedService<TelegramPollingService>();
builder.Services.AddHostedService<BotOutboxWorker>();

var host = builder.Build();
await host.RunAsync();

static string? FirstNonWhiteSpace(string? primary, string? fallback)
    => !string.IsNullOrWhiteSpace(primary) ? primary : fallback;
