using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NetScope.Cli.Api.Contracts;

[JsonConverter(typeof(LatestAnalysisStatusJsonConverter))]
public partial class LatestAnalysisStatus
{
    public AnalysisStatus? Value { get; init; }

    public override string ToString() => Value?.ToString() ?? string.Empty;
}

internal sealed class LatestAnalysisStatusJsonConverter : JsonConverter<LatestAnalysisStatus>
{
    public override LatestAnalysisStatus? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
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
                Enum.TryParse<AnalysisStatus>(raw, ignoreCase: true, out var parsed) &&
                Enum.IsDefined(parsed))
            {
                return new LatestAnalysisStatus { Value = parsed };
            }

            throw new JsonException($"Invalid AnalysisStatus value '{raw}'.");
        }

        throw new JsonException($"Unexpected token {reader.TokenType} when reading LatestAnalysisStatus.");
    }

    public override void Write(Utf8JsonWriter writer, LatestAnalysisStatus value, JsonSerializerOptions options)
    {
        if (value?.Value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStringValue(value.Value.Value.ToString());
    }
}
