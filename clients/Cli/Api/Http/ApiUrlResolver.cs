namespace NetScope.Cli.Api.Http;

public static class ApiUrlResolver
{
    private const string EnvironmentVariableName = "NETSCOPE_API_BASE_URL";

    public static bool TryResolve(string? commandLineValue, out Uri? baseUri, out string? error)
    {
        baseUri = null;
        error = null;

        var value = !string.IsNullOrWhiteSpace(commandLineValue)
            ? commandLineValue
            : Environment.GetEnvironmentVariable(EnvironmentVariableName);

        if (string.IsNullOrWhiteSpace(value))
        {
            error = "API URL is not configured. Specify --api-url or set NETSCOPE_API_BASE_URL.";
            return false;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            error = "API URL must be an absolute URL.";
            return false;
        }

        if (uri.Scheme is not ("http" or "https"))
        {
            error = "API URL must use HTTP or HTTPS.";
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            error = "API URL must not contain credentials.";
            return false;
        }

        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            error = "API base URL must not contain a query string or fragment.";
            return false;
        }

        baseUri = uri;
        return true;
    }

    public static Uri CreateHealthUri(Uri baseUri)
    {
        var baseAddress = baseUri.AbsoluteUri.TrimEnd('/');
        return new Uri($"{baseAddress}/health");
    }
}
