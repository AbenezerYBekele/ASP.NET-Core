using System.Text.Json;
using System.Text.Json.Serialization;

namespace TaskFlow.Api.Infrastructure;

/// <summary>
/// Reads and writes enums as exactly one of their names, ignoring case.
/// <see cref="JsonStringEnumConverter"/> also accepts comma-separated names and combines them as flags,
/// so "Medium, High" would become the undefined value 3.
/// </summary>
public sealed class StrictEnumConverter : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(Converter<>).MakeGenericType(typeToConvert))!;

    private sealed class Converter<TEnum> : JsonConverter<TEnum>
        where TEnum : struct, Enum
    {
        private static readonly Dictionary<string, TEnum> ValuesByName =
            Enum.GetNames<TEnum>().ToDictionary(name => name, Enum.Parse<TEnum>, StringComparer.OrdinalIgnoreCase);

        public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String && ValuesByName.TryGetValue(reader.GetString()!, out var value)
                ? value
                : throw new JsonException();

        // Never throws, so a bad value that is already stored cannot make a whole list unreadable.
        public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString());
    }
}
