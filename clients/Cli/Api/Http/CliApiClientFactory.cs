using NetScope.Cli.Commands;
using NetScope.Cli.Common;
using NetScope.Cli.Configuration;
using NetScope.Cli.Security;

namespace NetScope.Cli.Api.Http;

public sealed class CliApiClientFactory
{
    private readonly ITokenStore _tokenStore;

    public CliApiClientFactory(ITokenStore? tokenStore = null)
    {
        _tokenStore = tokenStore ?? new CredentialCacheTokenStore();
    }

    public Task<CliApiClientCreationResult> CreatePublicAsync(
        CliCommandSettings settings,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        return CreateAsync(settings, AuthMode.Public, timeout, cancellationToken);
    }

    public Task<CliApiClientCreationResult> CreateOptionalAuthAsync(
        CliCommandSettings settings,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        return CreateAsync(settings, AuthMode.Optional, timeout, cancellationToken);
    }

    public Task<CliApiClientCreationResult> CreateAuthenticatedAsync(
        CliCommandSettings settings,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        return CreateAsync(settings, AuthMode.Required, timeout, cancellationToken);
    }

    private async Task<CliApiClientCreationResult> CreateAsync(
        CliCommandSettings settings,
        AuthMode authMode,
        TimeSpan? timeout,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (!ConfigurationLoader.TryLoad(settings.ApiUrl, settings.OutputFormat, out var configuration, out var configurationError))
        {
            return CliApiClientCreationResult.Failure(ExitCodes.InvalidArguments, configurationError ?? "Некорректная конфигурация CLI.");
        }

        if (!ApiUrlResolver.TryResolve(configuration.Api.BaseUrl, out var baseUri, out var urlError))
        {
            return CliApiClientCreationResult.Failure(ExitCodes.InvalidArguments, urlError ?? "Некорректный API URL.");
        }

        string? accessToken = null;

        if (authMode != AuthMode.Public)
        {
            try
            {
                var storedToken = await _tokenStore.GetAsync(cancellationToken);
                accessToken = string.IsNullOrWhiteSpace(storedToken) ? null : storedToken;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                return CliApiClientCreationResult.Failure(
                    ExitCodes.UnexpectedError,
                    "Защищённое хранилище токенов недоступно. Не удалось получить сохранённые учётные данные.");
            }

            if (authMode == AuthMode.Required && accessToken is null)
            {
                return CliApiClientCreationResult.Failure(
                    ExitCodes.AuthenticationFailed,
                    "Требуется аутентификация. Сначала выполните вход.");
            }
        }

        var httpClient = ApiClientFactory.Create(baseUri!, timeout);
        var apiClient = new ApiClient(httpClient, accessToken);
        var scope = new CliApiClientScope(httpClient, apiClient, baseUri!, configuration);

        return CliApiClientCreationResult.Success(scope);
    }

    private enum AuthMode
    {
        Public,
        Optional,
        Required
    }
}

public sealed class CliApiClientScope : IDisposable
{
    private readonly HttpClient _httpClient;

    public CliApiClientScope(
        HttpClient httpClient,
        ApiClient apiClient,
        Uri baseUri,
        CliConfiguration configuration)
    {
        _httpClient = httpClient;
        ApiClient = apiClient;
        BaseUri = baseUri;
        Configuration = configuration;
    }

    public ApiClient ApiClient { get; }

    public Uri BaseUri { get; }

    public CliConfiguration Configuration { get; }

    public void Dispose()
    {
        _httpClient.Dispose();
    }
}

public sealed class CliApiClientCreationResult
{
    private CliApiClientCreationResult(bool isSuccess, CliApiClientScope? scope, int exitCode, string? errorMessage)
    {
        IsSuccess = isSuccess;
        Scope = scope;
        ExitCode = exitCode;
        ErrorMessage = errorMessage;
    }

    public bool IsSuccess { get; }

    public CliApiClientScope? Scope { get; }

    public int ExitCode { get; }

    public string? ErrorMessage { get; }

    public static CliApiClientCreationResult Success(CliApiClientScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return new CliApiClientCreationResult(true, scope, ExitCodes.Success, null);
    }

    public static CliApiClientCreationResult Failure(int exitCode, string errorMessage)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorMessage);
        return new CliApiClientCreationResult(false, null, exitCode, errorMessage);
    }
}
