using System.Text;

namespace Application.Common;

public static class SelectorHelper
{
    public const string UrlPrefix = "url_";

    public static bool TryDecodeUrlSelector(string selector, out string decodedUrl, out string? errorDetail)
    {
        decodedUrl = string.Empty;
        errorDetail = null;

        if (!selector.StartsWith(UrlPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var encoded = selector[UrlPrefix.Length..];
        if (string.IsNullOrWhiteSpace(encoded))
        {
            errorDetail = "Пустой Base64Url-селектор URL.";
            return false;
        }

        if (encoded.Contains('+', StringComparison.Ordinal) ||
            encoded.Contains('/', StringComparison.Ordinal) ||
            encoded.Contains('=', StringComparison.Ordinal))
        {
            errorDetail = "Некорректный формат Base64Url-селектора URL: символы '+', '/' и '=' не допускаются.";
            return false;
        }

        var base64 = encoded.Replace('-', '+').Replace('_', '/');
        var padding = (4 - (base64.Length % 4)) % 4;
        if (padding > 0)
        {
            base64 = base64.PadRight(base64.Length + padding, '=');
        }

        try
        {
            var bytes = Convert.FromBase64String(base64);
            decodedUrl = Encoding.UTF8.GetString(bytes);
            if (string.IsNullOrWhiteSpace(decodedUrl))
            {
                errorDetail = "Декодированный URL не может быть пустым.";
                return false;
            }

            return true;
        }
        catch (FormatException)
        {
            errorDetail = "Некорректный Base64Url-селектор URL.";
            return false;
        }
    }

    public static bool TryNormalizeGitHubRepoUrl(string rawUrl, out string normalizedUrl)
    {
        return TryNormalizeGitHubRepoUrl(rawUrl, out normalizedUrl, out _, out _);
    }

    public static bool TryNormalizeGitHubRepoUrl(string rawUrl, out string normalizedUrl, out string owner, out string repo)
    {
        normalizedUrl = string.Empty;
        owner = string.Empty;
        repo = string.Empty;

        if (string.IsNullOrWhiteSpace(rawUrl) ||
            rawUrl.Any(char.IsWhiteSpace) ||
            !Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !uri.IsDefaultPort ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        var path = uri.AbsolutePath.Trim('/');
        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^4];
        }

        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length != 2 || string.IsNullOrWhiteSpace(segments[0]) || string.IsNullOrWhiteSpace(segments[1]))
        {
            return false;
        }

        owner = segments[0].ToLowerInvariant();
        repo = segments[1].ToLowerInvariant();
        normalizedUrl = $"https://github.com/{owner}/{repo}";
        return true;
    }

    public static bool TryNormalizeGitHubCommitUrl(string rawUrl, out string normalizedUrl)
    {
        return TryNormalizeGitHubCommitUrl(rawUrl, out normalizedUrl, out _, out _, out _);
    }

    public static bool TryNormalizeGitHubCommitUrl(
        string rawUrl,
        out string normalizedUrl,
        out string owner,
        out string repo,
        out string sha)
    {
        normalizedUrl = string.Empty;
        owner = string.Empty;
        repo = string.Empty;
        sha = string.Empty;

        if (string.IsNullOrWhiteSpace(rawUrl) ||
            rawUrl.Any(char.IsWhiteSpace) ||
            !Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !uri.IsDefaultPort ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length != 4 ||
            !string.Equals(segments[2], "commit", StringComparison.OrdinalIgnoreCase) ||
            !IsHexString(segments[3]) ||
            segments[3].Length < 7 ||
            segments[3].Length > 64)
        {
            return false;
        }

        owner = segments[0].ToLowerInvariant();
        repo = segments[1].ToLowerInvariant();
        sha = segments[3].ToLowerInvariant();
        normalizedUrl = $"https://github.com/{owner}/{repo}/commit/{sha}";
        return true;
    }

    public static bool IsHexString(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        foreach (var ch in value)
        {
            var isHex = (ch >= '0' && ch <= '9') ||
                        (ch >= 'a' && ch <= 'f') ||
                        (ch >= 'A' && ch <= 'F');
            if (!isHex)
            {
                return false;
            }
        }

        return true;
    }
}
