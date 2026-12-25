using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Planetary.Simulation;

// Persist IEEE-754 bits, independent of the host's decimal formatter/parser.
// Legacy numeric JSON is accepted, but precision lost in old files cannot be recovered.
public static class CheckpointCodec
{
    private static readonly JsonSerializerOptions Options = CreateOptions();
    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new ExactDoubleConverter());
        return options;
    }

    public static string Serialize(LayerCheckpoint checkpoint) => JsonSerializer.Serialize(checkpoint, Options);
    public static string SerializeClimate(ClimateCheckpoint checkpoint) => JsonSerializer.Serialize(checkpoint, Options);
    public static ClimateCheckpoint DeserializeClimate(string json) => JsonSerializer.Deserialize<ClimateCheckpoint>(json, Options)
        ?? throw new ArgumentException("Missing climate checkpoint.");
    public static LayerCheckpoint Deserialize(string json) => JsonSerializer.Deserialize<LayerCheckpoint>(json, Options)
        ?? throw new ArgumentException("Missing checkpoint.");
    public static string EncodeDouble(double value)
    {
        if (!double.IsFinite(value)) throw new ArgumentException("Non-finite checkpoint value.");
        return "f64:" + BitConverter.DoubleToInt64Bits(value).ToString("X16", CultureInfo.InvariantCulture);
    }
    public static double DecodeDouble(string encoded)
    {
        if (encoded == null || encoded.Length != 20 || !encoded.StartsWith("f64:", StringComparison.Ordinal) ||
            !ulong.TryParse(encoded.AsSpan(4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var bits))
            throw new FormatException("Invalid exact double encoding.");
        double value = BitConverter.Int64BitsToDouble(unchecked((long)bits));
        if (!double.IsFinite(value)) throw new FormatException("Non-finite exact double value.");
        return value;
    }

    private sealed class ExactDoubleConverter : JsonConverter<double>
    {
        public override double Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String) return DecodeDouble(reader.GetString()!);
            if (reader.TokenType != JsonTokenType.Number) throw new JsonException("Expected exact double or legacy number.");
            double value = reader.GetDouble();
            if (!double.IsFinite(value)) throw new JsonException("Non-finite legacy double.");
            return value;
        }
        public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options) =>
            writer.WriteStringValue(EncodeDouble(value));
    }
}
