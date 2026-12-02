
namespace NetScope.Cli.Api.Http;

public static class ApiUrlResolver
{
    public static bool TryResolve(string? value, out Uri? baseUri, out string? error)
    {
        baseUri = null;
        error = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            error = "API URL is not configured. Specify --api-url or configure NETSCOPE_API_BASE_URL.";
            return false;
        }

        value = value.Trim();

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            error = "API URL must be an absolute URL.";
            return false;
        }

        if (uri.Scheme is not ("http" or "https") || string.IsNullOrWhiteSpace(uri.Host))
        {
            error = "API URL must be a valid HTTP or HTTPS URL.";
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

        if (!uri.AbsoluteUri.EndsWith('/'))
        {
            uri = new Uri($"{uri.AbsoluteUri}/", UriKind.Absolute);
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
