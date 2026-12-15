using System.Text;
using System.Text.RegularExpressions;

namespace NetScope.Analyzers.SecurityAnalyzer.Rules;

internal static class RulePathMatcher
{
    public static bool IsExcluded(string filePath, IReadOnlyList<string>? excludedPaths)
    {
        if (excludedPaths is null || excludedPaths.Count == 0 || string.IsNullOrWhiteSpace(filePath))
        {
            return false;
        }

        var normalizedPath = filePath.Replace('\\', '/').TrimStart('/');

        foreach (var rawPattern in excludedPaths)
        {
            if (string.IsNullOrWhiteSpace(rawPattern))
            {
                continue;
            }

            var pattern = rawPattern.Trim().Replace('\\', '/').TrimStart('/');
            if (pattern.Length == 0)
            {
                continue;
            }

            if (GlobToRegex(pattern).IsMatch(normalizedPath))
            {
                return true;
            }
        }

        return false;
    }

    private static Regex GlobToRegex(string glob)
    {
        var sb = new StringBuilder("^");

        for (var i = 0; i < glob.Length; i++)
        {
            var ch = glob[i];
            if (ch == '*')
            {
                if (i + 1 < glob.Length && glob[i + 1] == '*')
                {
                    if (i + 2 < glob.Length && glob[i + 2] == '/')
                    {
                        sb.Append("(?:.*/)?");
                        i += 2;
                    }
                    else
                    {
                        sb.Append(".*");
                        i++;
                    }
                }
                else
                {
                    sb.Append("[^/]*");
                }
            }
            else if (ch == '?')
            {
                sb.Append("[^/]");
            }
            else
            {
                sb.Append(Regex.Escape(ch.ToString()));
            }
        }

        sb.Append('$');
        return new Regex(sb.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
