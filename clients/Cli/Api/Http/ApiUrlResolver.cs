
namespace NetScope.Cli.Api.Http;

public static class ApiUrlResolver
{
    public static bool TryResolve(string? value, out Uri? baseUri, out string? error)
    {
        baseUri = null;
        error = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            error = "API URL не настроен. Укажите --api-url или настройте NETSCOPE_API_BASE_URL.";
            return false;
        }

        value = value.Trim();

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            error = "API URL должен быть абсолютным URL.";
            return false;
        }

        if (uri.Scheme is not ("http" or "https") || string.IsNullOrWhiteSpace(uri.Host))
        {
            error = "API URL должен быть корректным HTTP или HTTPS URL.";
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            error = "API URL не должен содержать учётные данные.";
            return false;
        }

        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            error = "Базовый URL API не должен содержать строку запроса или фрагмент.";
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
