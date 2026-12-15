using NetScope.Backend.Api.Authentication;
using NetScope.Backend.Api.BackgroundServices;
using NetScope.Backend.Api.Common;
using NetScope.Backend.Api.Health;
using NetScope.Backend.Api.OpenApi;
using NetScope.Backend.Application.Analyzers;
using NetScope.Backend.Application.Configuration;
using NetScope.Backend.Application.Interfaces;
using NetScope.Backend.Application.Interfaces.Repositories;
using NetScope.Backend.Application.Services;
using NetScope.Analyzers.CSharpAnalyzer;
using NetScope.Analyzers.DatabaseAnalyzer;
using NetScope.Analyzers.DatabaseAnalyzer.Process;
using NetScope.Analyzers.DatabaseAnalyzer.Roslyn;
using NetScope.Analyzers.DatabaseAnalyzer.Runner;
using NetScope.Backend.Infrastructure.Data;
using NetScope.Backend.Infrastructure.GitHub;
using NetScope.Backend.Infrastructure.Repository;
using NetScope.Backend.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Serilog;
using Serilog.Events;
using System.Globalization;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;

var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
try { Console.OutputEncoding = utf8NoBom; } catch (IOException) { }
try { Console.InputEncoding = utf8NoBom; } catch (IOException) { }

var builder = WebApplication.CreateBuilder(args);

const string serilogOutputTemplate = "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} {Level:u3}] [{SourceContext}] {Message:lj}{NewLine}{Exception}";

var logLevelSection = builder.Configuration.GetSection("Logging:LogLevel");
var defaultLogLevel = ParseSerilogLevel(logLevelSection["Default"], LogEventLevel.Information);

var serilogConfig = new LoggerConfiguration()
    .MinimumLevel.Is(defaultLogLevel)
    .Enrich.FromLogContext()
    .WriteTo.Console(outputTemplate: serilogOutputTemplate);

foreach (var levelEntry in logLevelSection.GetChildren())
{
    if (string.Equals(levelEntry.Key, "Default", StringComparison.OrdinalIgnoreCase) ||
        string.IsNullOrWhiteSpace(levelEntry.Value))
    {
        continue;
    }

    serilogConfig.MinimumLevel.Override(
        levelEntry.Key,
        ParseSerilogLevel(levelEntry.Value, defaultLogLevel));
}

if (builder.Configuration.GetValue("Logging:File:Enabled", true))
{
    var logFilePath = builder.Configuration["Logging:File:Path"];
    if (string.IsNullOrWhiteSpace(logFilePath))
    {
        logFilePath = "logs/netscope-.log";
    }

    var rollingIntervalRaw = builder.Configuration["Logging:File:RollingInterval"];
    var rollingInterval = Enum.TryParse<RollingInterval>(rollingIntervalRaw, ignoreCase: true, out var parsedInterval)
        ? parsedInterval
        : RollingInterval.Hour;

    var retainedFileCountLimit = builder.Configuration.GetValue<int?>("Logging:File:RetainedFileCountLimit") ?? 168;

    var logDirectory = Path.GetDirectoryName(Path.GetFullPath(logFilePath));
    if (!string.IsNullOrWhiteSpace(logDirectory))
    {
        Directory.CreateDirectory(logDirectory);
    }

    serilogConfig.WriteTo.File(
        path: logFilePath,
        outputTemplate: serilogOutputTemplate,
        rollingInterval: rollingInterval,
        retainedFileCountLimit: retainedFileCountLimit > 0 ? retainedFileCountLimit : null,
        shared: true);
}

var serilogLogger = serilogConfig.CreateLogger();
builder.Logging.ClearProviders();
builder.Logging.AddSerilog(serilogLogger, dispose: true);

static LogEventLevel ParseSerilogLevel(string? levelName, LogEventLevel fallback)
{
    if (string.IsNullOrWhiteSpace(levelName))
    {
        return fallback;
    }

    return levelName.Trim().ToLowerInvariant() switch
    {
        "trace" => LogEventLevel.Verbose,
        "debug" => LogEventLevel.Debug,
        "information" => LogEventLevel.Information,
        "warning" => LogEventLevel.Warning,
        "error" => LogEventLevel.Error,
        "critical" => LogEventLevel.Fatal,
        "none" => (LogEventLevel)((int)LogEventLevel.Fatal + 1),
        _ => fallback
    };
}

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Строка подключения 'DefaultConnection' не найдена.");

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));

builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IProjectRepository, ProjectRepository>();
builder.Services.AddScoped<ICommitRepository, CommitRepository>();
builder.Services.AddScoped<IAnalysisRepository, AnalysisRepository>();
builder.Services.AddScoped<IProjectRuleRepository, ProjectRuleRepository>();
builder.Services.AddScoped<IRoleRepository, RoleRepository>();
builder.Services.AddScoped<IBotAccountRepository, BotAccountRepository>();
builder.Services.AddScoped<IBotLinkTokenRepository, BotLinkTokenRepository>();
builder.Services.AddScoped<IBotNotificationRepository, BotNotificationRepository>();
builder.Services.AddScoped<IDashboardReadRepository, DashboardReadRepository>();
builder.Services.AddScoped<IPasswordHasher, PasswordHasher>();
builder.Services.AddScoped<ITokenService, JwtTokenService>();
builder.Services.AddScoped<IAnalyzer, NetScope.Analyzers.CSharpAnalyzer.CSharpAnalyzer>();
builder.Services.AddScoped<RoslynModelInspector>();
builder.Services.AddScoped<IRoslynMetadataExtractor, RoslynMetadataExtractor>();
var analysisQueueOptions = AnalysisQueueOptions.CreateAndValidate(
    leaseDurationSeconds: builder.Configuration.GetValue<int?>("AnalysisQueue:LeaseDurationSeconds"),
    pollingDelaySeconds: builder.Configuration.GetValue<int?>("AnalysisQueue:PollingDelaySeconds"),
    errorRetryDelaySeconds: builder.Configuration.GetValue<int?>("AnalysisQueue:ErrorRetryDelaySeconds"),
    cleanupIntervalSeconds: builder.Configuration.GetValue<int?>("AnalysisQueue:CleanupIntervalSeconds"),
    cleanupInitialDelaySeconds: builder.Configuration.GetValue<int?>("AnalysisQueue:CleanupInitialDelaySeconds"),
    criticalOperationTimeoutSeconds: builder.Configuration.GetValue<int?>("AnalysisQueue:CriticalOperationTimeoutSeconds"),
    defaultMaxAttempts: builder.Configuration.GetValue<int?>("AnalysisQueue:DefaultMaxAttempts"),
    retryBaseDelaySeconds: builder.Configuration.GetValue<int?>("AnalysisQueue:RetryBaseDelaySeconds"),
    retryMaxDelaySeconds: builder.Configuration.GetValue<int?>("AnalysisQueue:RetryMaxDelaySeconds"),
    retryMaxRateLimitWaitMinutes: builder.Configuration.GetValue<int?>("AnalysisQueue:RetryMaxRateLimitWaitMinutes"));
builder.Services.AddSingleton(analysisQueueOptions);

var repositorySourceOptions = RepositorySourceOptions.CreateAndValidate(
    maxArchiveSizeBytes: builder.Configuration.GetValue<long?>("RepositorySource:MaxArchiveSizeBytes"),
    maxSingleFileSizeBytes: builder.Configuration.GetValue<long?>("RepositorySource:MaxSingleFileSizeBytes"),
    maxTotalExtractedSizeBytes: builder.Configuration.GetValue<long?>("RepositorySource:MaxTotalExtractedSizeBytes"),
    maxFileCount: builder.Configuration.GetValue<int?>("RepositorySource:MaxFileCount"),
    storagePath: builder.Configuration["RepositorySource:StoragePath"] ?? builder.Configuration["Storage:AnalysisPath"]);
builder.Services.AddSingleton(repositorySourceOptions);

var databaseAnalyzerOptions = DatabaseAnalyzerOptions.CreateAndValidate(
    image: builder.Configuration["DatabaseAnalyzer:Image"],
    containerTimeoutSeconds: builder.Configuration.GetValue<int?>("DatabaseAnalyzer:ContainerTimeoutSeconds"),
    memoryLimit: builder.Configuration["DatabaseAnalyzer:MemoryLimit"],
    cpuLimit: builder.Configuration["DatabaseAnalyzer:CpuLimit"],
    pidsLimit: builder.Configuration.GetValue<int?>("DatabaseAnalyzer:PidsLimit"),
    maxOutputFileSizeBytes: builder.Configuration.GetValue<long?>("DatabaseAnalyzer:MaxOutputFileSizeBytes"));
builder.Services.AddSingleton(databaseAnalyzerOptions);

var rateLimitingOptions = RateLimitingOptions.CreateAndValidate(
    authTokenLimit: builder.Configuration.GetValue<int?>("RateLimiting:AuthTokenLimit"),
    authTokensPerPeriod: builder.Configuration.GetValue<int?>("RateLimiting:AuthTokensPerPeriod"),
    authReplenishmentPeriodSeconds: builder.Configuration.GetValue<int?>("RateLimiting:AuthReplenishmentPeriodSeconds"),
    botTokenLimit: builder.Configuration.GetValue<int?>("RateLimiting:BotTokenLimit"),
    botTokensPerPeriod: builder.Configuration.GetValue<int?>("RateLimiting:BotTokensPerPeriod"),
    botReplenishmentPeriodSeconds: builder.Configuration.GetValue<int?>("RateLimiting:BotReplenishmentPeriodSeconds"));
builder.Services.AddSingleton(rateLimitingOptions);

var analysisStoragePath = repositorySourceOptions.StoragePath;

builder.Services.AddSingleton<NetScope.Backend.Application.Interfaces.IWorkspaceFileLockProvider>(
    _ => new NetScope.Backend.Infrastructure.Storage.WorkspaceFileLockProvider(analysisStoragePath));

builder.Services.AddSingleton<NetScope.Analyzers.DatabaseAnalyzer.Runner.IAnalysisLeaseGuardProvider>(
    sp => new PostgreSqlAnalysisLeaseGuardProvider(
        connectionString,
        sp.GetRequiredService<NetScope.Backend.Application.Interfaces.IWorkspaceFileLockProvider>(),
        sp.GetRequiredService<ILoggerFactory>().CreateLogger<PostgreSqlAnalysisLeaseGuardProvider>()));
builder.Services.AddSingleton<NetScope.Backend.Application.Interfaces.IAnalysisLeaseGuardProvider>(sp => sp.GetRequiredService<NetScope.Analyzers.DatabaseAnalyzer.Runner.IAnalysisLeaseGuardProvider>());
var exchangeVolume = builder.Configuration["Docker:ExchangeVolume"];
if (string.IsNullOrWhiteSpace(exchangeVolume))
{
    throw new InvalidOperationException("Имя тома обмена Docker 'Docker:ExchangeVolume' не настроено или пусто.");
}

builder.Services.AddScoped<IContainerProcessAdapter, DockerCliProcessAdapter>();
builder.Services.AddScoped<IDatabaseContainerRunner>(sp => new DatabaseContainerRunner(
    processAdapter: sp.GetRequiredService<IContainerProcessAdapter>(),
    image: databaseAnalyzerOptions.Image,
    leaseGuardProvider: sp.GetService<NetScope.Analyzers.DatabaseAnalyzer.Runner.IAnalysisLeaseGuardProvider>(),
    exchangeVolume: exchangeVolume,
    logger: sp.GetService<ILogger<DatabaseContainerRunner>>(),
    options: databaseAnalyzerOptions));
builder.Services.AddScoped<IAnalyzer>(sp => new NetScope.Analyzers.DatabaseAnalyzer.DatabaseAnalyzer(
    sp.GetRequiredService<IRoslynMetadataExtractor>())
{
    ContainerRunner = sp.GetService<IDatabaseContainerRunner>(),
    Options = databaseAnalyzerOptions
});
builder.Services.AddScoped<IAnalyzer, NetScope.Analyzers.SqlAnalyzer.SqlAnalyzer>();
builder.Services.AddScoped<IAnalyzer, NetScope.Analyzers.SecurityAnalyzer.SecurityAnalyzer>();
builder.Services.AddScoped<IDatabaseInitializer, DatabaseInitializer>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("Database", tags: ["ready"]);

var tokenEncryptionKeyBase64 = builder.Configuration["Security:TokenEncryptionKey"];
if (string.IsNullOrWhiteSpace(tokenEncryptionKeyBase64))
{
    throw new InvalidOperationException("Ключ шифрования токенов 'Security:TokenEncryptionKey' не настроен.");
}

byte[] tokenEncryptionKey;
try
{
    tokenEncryptionKey = Convert.FromBase64String(tokenEncryptionKeyBase64);
}
catch (FormatException ex)
{
    throw new InvalidOperationException("Ключ шифрования токенов 'Security:TokenEncryptionKey' имеет некорректный формат Base64.", ex);
}

if (tokenEncryptionKey.Length != 32)
{
    throw new InvalidOperationException(
        $"Ключ шифрования токенов должен иметь длину 32 байта (AES-256). Фактическая длина: {tokenEncryptionKey.Length} байт.");
}

builder.Services.AddSingleton<ITokenEncryptionService>(new AesGcmTokenEncryptionService(tokenEncryptionKey));

builder.Services.AddHttpClient<IGitHubService, GitHubService>(client =>
{
    client.BaseAddress = new Uri("https://api.github.com/");
    client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CourseProject", "1.0"));
    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
});

builder.Services.AddHttpClient<IRepositorySourceService, RepositorySourceService>(client =>
{
    client.BaseAddress = new Uri("https://api.github.com/");
    client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CourseProject", "1.0"));
    client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
});

builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<CommitService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ProjectService>();
builder.Services.AddSingleton<IGitHubSyncCoordinator, NetScope.Backend.Infrastructure.Services.GitHubSyncCoordinator>();
builder.Services.AddScoped<GitHubSyncService>();
builder.Services.AddSingleton<IAnalysisRetryPolicy>(_ => new AnalysisRetryPolicy(analysisQueueOptions));
builder.Services.AddScoped<AnalysisService>();
builder.Services.AddScoped<ProjectRuleService>();
builder.Services.AddScoped<IAnalysisCleanupService, NetScope.Backend.Infrastructure.Storage.AnalysisCleanupService>();
builder.Services.AddScoped<IGitHubCredentialService, GitHubCredentialService>();
var botTokenLifetimeMinutes = builder.Configuration.GetValue<int?>("Bot:LinkTokenLifetimeMinutes");
var botUsername = builder.Configuration["Bot:Username"];
var botNotificationMaxAttempts = builder.Configuration.GetValue<int?>("Bot:NotificationMaxAttempts");
var botNotificationLeaseSeconds = builder.Configuration.GetValue<int?>("Bot:NotificationLeaseSeconds");
var botNotificationMaxBatchSize = builder.Configuration.GetValue<int?>("Bot:NotificationMaxBatchSize");
var botNotificationRetryBaseSeconds = builder.Configuration.GetValue<int?>("Bot:NotificationRetryBaseSeconds");
var botNotificationRetryMaxSeconds = builder.Configuration.GetValue<int?>("Bot:NotificationRetryMaxSeconds");
var botOptions = BotOptions.ValidateAndNormalize(
    botTokenLifetimeMinutes,
    botUsername,
    botNotificationMaxAttempts,
    botNotificationLeaseSeconds,
    botNotificationMaxBatchSize,
    botNotificationRetryBaseSeconds,
    botNotificationRetryMaxSeconds);
builder.Services.AddSingleton(botOptions);
builder.Services.AddScoped<BotIntegrationService>();
builder.Services.AddScoped<BotAccessService>();
builder.Services.AddScoped<BotOutboxService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddHostedService<AnalysisBackgroundService>();
builder.Services.AddHostedService<AnalysisCleanupBackgroundService>();
builder.Services.AddScoped<ApiJwtEvents>();

var allowedOriginsConfig = builder.Configuration["Cors:AllowedOrigins"];
var corsOrigins = ApiCorsPolicies.ParseAndValidateOrigins(allowedOriginsConfig);

builder.Services.AddCors(options =>
{
    options.AddPolicy(ApiCorsPolicies.FrontendDevPolicy, policy =>
    {
        policy.WithOrigins(corsOrigins)
              .WithMethods(ApiCorsPolicies.AllowedMethods)
              .WithHeaders(ApiCorsPolicies.AllowedHeaders);
    });
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.ContentType = "application/problem+json";

        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfterSpan))
        {
            var seconds = Math.Max(1, (int)Math.Ceiling(retryAfterSpan.TotalSeconds));
            context.HttpContext.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        }

        var traceId = context.HttpContext.TraceIdentifier ?? Guid.NewGuid().ToString();
        var instance = context.HttpContext.Request.Path.Value ?? string.Empty;

        var problemDetails = new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Слишком много запросов",
            Detail = "Превышен лимит частоты запросов. Пожалуйста, повторите попытку позже.",
            Instance = instance,
            Type = "https://httpstatuses.com/429"
        };
        problemDetails.Extensions["code"] = ApiErrorCodes.RateLimitExceeded;
        problemDetails.Extensions["traceId"] = traceId;

        await context.HttpContext.Response.WriteAsJsonAsync(
            problemDetails,
            options: (JsonSerializerOptions?)null,
            contentType: "application/problem+json",
            cancellationToken: cancellationToken);
    };

    options.AddPolicy(RateLimitingPolicies.AuthPolicy, httpContext =>
    {
        var remoteIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        return RateLimitPartition.GetTokenBucketLimiter(
            remoteIp,
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = rateLimitingOptions.AuthTokenLimit,
                TokensPerPeriod = rateLimitingOptions.AuthTokensPerPeriod,
                ReplenishmentPeriod = TimeSpan.FromSeconds(rateLimitingOptions.AuthReplenishmentPeriodSeconds),
                AutoReplenishment = true,
                QueueLimit = 0,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst
            });
    });

    options.AddPolicy(RateLimitingPolicies.BotIntegrationPolicy, httpContext =>
    {
        var remoteIp = httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        return RateLimitPartition.GetTokenBucketLimiter(
            remoteIp,
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = rateLimitingOptions.BotTokenLimit,
                TokensPerPeriod = rateLimitingOptions.BotTokensPerPeriod,
                ReplenishmentPeriod = TimeSpan.FromSeconds(rateLimitingOptions.BotReplenishmentPeriodSeconds),
                AutoReplenishment = true,
                QueueLimit = 0,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst
            });
    });
});

var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException("Секретный ключ JWT не настроен.");

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException("Издатель токена JWT (issuer) не настроен.");

var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException("Аудитория токена JWT (audience) не настроена.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };

        options.EventsType = typeof(ApiJwtEvents);
    })
    .AddScheme<BotApiKeyAuthenticationOptions, BotApiKeyAuthenticationHandler>(
        BotApiKeyAuthenticationDefaults.AuthenticationScheme,
        _ => { });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(BotApiKeyAuthenticationDefaults.BotPolicy, policy =>
    {
        policy.AddAuthenticationSchemes(BotApiKeyAuthenticationDefaults.AuthenticationScheme);
        policy.RequireAuthenticatedUser();
        policy.RequireClaim(
            BotApiKeyAuthenticationDefaults.ServiceClaimType,
            BotApiKeyAuthenticationDefaults.ServiceClaimValue);
    });
});

builder.Services.AddProblemDetails(ApiProblemDetails.ConfigureProblemDetails);

builder.Services.Configure<ApiBehaviorOptions>(ApiProblemDetails.ConfigureInvalidModelStateResponse);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "CourseProject API",
        Version = "v1",
        Description = "REST API сервиса автоматизированного аудита исходного кода и схем реляционных баз данных CourseProject."
    });

    options.SupportNonNullableReferenceTypes();
    options.UseAllOfToExtendReferenceSchemas();
    options.MapType<JsonElement>(() => new OpenApiSchema
    {
        Type = JsonSchemaType.Object,
        AdditionalPropertiesAllowed = true,
        Description = "Произвольный JSON-объект с данными уведомления."
    });

    options.CustomOperationIds(apiDesc =>
    {
        if (apiDesc.ActionDescriptor is ControllerActionDescriptor cad)
        {
            return $"{cad.ControllerName}_{cad.ActionName}";
        }

        return apiDesc.RelativePath;
    });

    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath))
    {
        options.IncludeXmlComments(xmlPath);
    }

    var appXmlPath = Path.Combine(AppContext.BaseDirectory, "Application.xml");
    if (File.Exists(appXmlPath))
    {
        options.IncludeXmlComments(appXmlPath);
    }

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Введите чистый JWT-токен (без префикса Bearer)"
    });

    options.AddSecurityDefinition(BotApiKeyAuthenticationDefaults.AuthenticationScheme, new OpenApiSecurityScheme
    {
        Name = BotApiKeyAuthenticationDefaults.HeaderName,
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Description = "Сервисный ключ аутентификации Bot-клиента (X-NetScope-Bot-Key)."
    });

    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });

    options.OperationFilter<OpenApiSecurityRequirementsOperationFilter>();
    options.OperationFilter<ProblemDetailsOperationFilter>();
    options.OperationFilter<PaginationParametersOperationFilter>();
    options.SchemaFilter<ProblemDetailsSchemaFilter>();
    options.SchemaFilter<UpdateUserRoleDtoSchemaFilter>();
    options.SchemaFilter<NullableEnumSchemaFilter>();
    options.DocumentFilter<ValidationProblemDetailsDocumentFilter>();
});

var app = builder.Build();

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

app.UseExceptionHandler();
app.UseStatusCodePages();

var enableSwagger = app.Environment.IsDevelopment() ||
    builder.Configuration.GetValue<bool>("Swagger:Enabled");

if (enableSwagger)
{
    app.UseSwagger(options =>
    {
        options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_2;
    });
    app.UseSwaggerUI();
}

var httpsPort = builder.Configuration.GetValue<int?>("HttpsRedirection:HttpsPort")
    ?? builder.Configuration.GetValue<int?>("ASPNETCORE_HTTPS_PORT")
    ?? builder.Configuration.GetValue<int?>("HTTPS_PORT");

var enableHttpsRedirection = app.Environment.IsDevelopment() ||
    httpsPort.HasValue ||
    builder.Configuration.GetValue<bool>("HttpsRedirection:Enabled", false);

if (enableHttpsRedirection)
{
    app.UseHttpsRedirection();
}

app.UseCors(ApiCorsPolicies.FrontendDevPolicy);

app.UseAuthentication();
app.UseAuthorization();

app.UseRateLimiter();

app.MapHealthChecks("/health");

app.MapControllers();

using (var scope = app.Services.CreateScope())
{
    var initializer = scope.ServiceProvider.GetRequiredService<IDatabaseInitializer>();
    await initializer.InitializeAsync();
}

app.Run();

/// <summary>
/// Точка входа приложения, используемая для интеграционного тестирования WebApplicationFactory.
/// </summary>
public partial class Program { }
