using System.Text.Encodings.Web;
using System.Text.Json;

namespace NetScope.Cli.Common;

internal static class CliJson
{
    public static readonly JsonSerializerOptions OutputOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string Serialize<T>(T value)
    {
        return JsonSerializer.Serialize(value, OutputOptions);
    }
}
