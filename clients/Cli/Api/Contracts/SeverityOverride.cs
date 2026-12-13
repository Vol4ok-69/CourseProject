using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NetScope.Cli.Api.Contracts;

[JsonConverter(typeof(SeverityOverrideJsonConverter))]
public partial class SeverityOverride
{
    public Severity? Value { get; init; }

    public override string ToString() => Value?.ToString() ?? string.Empty;
}

[JsonConverter(typeof(SeverityOverride2JsonConverter))]
public partial class SeverityOverride2
{
    public Severity? Value { get; init; }

    public override string ToString() => Value?.ToString() ?? string.Empty;
}

internal sealed class SeverityOverrideJsonConverter : JsonConverter<SeverityOverride>
{
    public override SeverityOverride? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var parsed = SeverityOverrideJsonHelper.ReadSeverity(ref reader, nameof(SeverityOverride));
        return parsed.HasValue ? new SeverityOverride { Value = parsed.Value } : null;
    }

    public override void Write(Utf8JsonWriter writer, SeverityOverride value, JsonSerializerOptions options)
    {
        if (value.Value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStringValue(value.Value.Value.ToString());
    }
}

internal sealed class SeverityOverride2JsonConverter : JsonConverter<SeverityOverride2>
{
    public override SeverityOverride2? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var parsed = SeverityOverrideJsonHelper.ReadSeverity(ref reader, nameof(SeverityOverride2));
        return parsed.HasValue ? new SeverityOverride2 { Value = parsed.Value } : null;
    }

    public override void Write(Utf8JsonWriter writer, SeverityOverride2 value, JsonSerializerOptions options)
    {
        if (value.Value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStringValue(value.Value.Value.ToString());
    }
}

internal static class SeverityOverrideJsonHelper
{
    public static Severity? ReadSeverity(ref Utf8JsonReader reader, string typeName)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            var raw = reader.GetString();
            if (!string.IsNullOrWhiteSpace(raw) &&
                !long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) &&
                Enum.TryParse<Severity>(raw, ignoreCase: true, out var parsed) &&
                Enum.IsDefined(parsed))
            {
                return parsed;
            }

            throw new JsonException($"Invalid Severity value '{raw}'.");
        }

        throw new JsonException($"Unexpected token {reader.TokenType} when reading {typeName}.");
    }
}
