using System.Text.Json;
using System.Text.Json.Serialization;

namespace NetScope.Cli.Api.Contracts;

[JsonConverter(typeof(HistoryClassification2JsonConverter))]
public partial class HistoryClassification2
{
    public HistoryClassification? Value { get; init; }

    public override string ToString() => Value?.ToString() ?? string.Empty;
}

internal sealed class HistoryClassification2JsonConverter : JsonConverter<HistoryClassification2>
{
    public override HistoryClassification2? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            var raw = reader.GetString();
            if (!string.IsNullOrWhiteSpace(raw) &&
                !long.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out _) &&
                Enum.TryParse<HistoryClassification>(raw, ignoreCase: true, out var parsed) &&
                Enum.IsDefined(parsed))
            {
                return new HistoryClassification2 { Value = parsed };
            }

            throw new JsonException($"Invalid HistoryClassification value '{raw}'.");
        }

        throw new JsonException($"Unexpected token {reader.TokenType} when reading HistoryClassification2.");
    }

    public override void Write(Utf8JsonWriter writer, HistoryClassification2 value, JsonSerializerOptions options)
    {
        if (value.Value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStringValue(value.Value.Value.ToString());
    }
}
