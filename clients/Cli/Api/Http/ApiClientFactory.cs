namespace NetScope.Cli.Api.Http;

public static class ApiClientFactory
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    public static HttpClient Create(Uri baseUri, TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(baseUri);

        var effectiveTimeout = timeout ?? DefaultTimeout;

        if (effectiveTimeout <= TimeSpan.Zero &&
            effectiveTimeout != Timeout.InfiniteTimeSpan)
        {
            throw new ArgumentOutOfRangeException(nameof(timeout), "HTTP client timeout must be greater than zero.");
        }

        var client = new HttpClient
        {
            BaseAddress = baseUri,
            Timeout = effectiveTimeout
        };

        client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/problem+json");

        return client;
    }
}
