using System.Globalization;
using System.Text;

namespace NetScope.Bot.Api;

/// <summary>
/// Подготавливает строковый селектор проекта к использованию в одном сегменте пути запроса.
/// </summary>
internal static class SelectorPath
{
    private const string SelPrefix = "sel_";

    /// <summary>
    /// Преобразует селектор в route-safe значение одного сегмента пути.
    /// Положительные числовые ID передаются без изменений; все остальные значения кодируются
    /// в формате <c>sel_&lt;base64url&gt;</c> от UTF-8-представления исходной строки.
    /// </summary>
    public static string Encode(string selector)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(selector);

        var value = selector.Trim();

        if (IsNumericId(value))
        {
            return value;
        }

        var bytes = Encoding.UTF8.GetBytes(value);

        var base64Url = Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        return SelPrefix + base64Url;
    }

    private static bool IsNumericId(string value)
    {
        return int.TryParse(
                value,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var id)
            && id > 0;
    }
}
