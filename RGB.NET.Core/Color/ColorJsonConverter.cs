using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Converts a <see cref="Color"/> to and from JSON.
/// </summary>
/// <remarks>
/// Colors that are exact at 8 bit per component are written as hex string "#AARRGGBB", all others as object <c>{ "a": 1, "r": 0.5, "g": 0, "b": 0 }</c>, so nothing is lost.
/// Both forms are read, strings also as "#RRGGBB".
/// </remarks>
public sealed class ColorJsonConverter : JsonConverter<Color>
{
    #region Methods

    /// <inheritdoc />
    public override Color Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType switch
        {
            JsonTokenType.String => Color.TryParse(reader.GetString(), out Color color)
                                        ? color
                                        : throw new JsonException($"'{reader.GetString()}' is not a valid color. Expected '#RRGGBB' or '#AARRGGBB'."),
            JsonTokenType.StartObject => ReadObject(ref reader),
            _ => throw new JsonException($"Expected a color as string '#AARRGGBB' or as object with 'a', 'r', 'g' and 'b', got {reader.TokenType}.")
        };

    private static Color ReadObject(ref Utf8JsonReader reader)
    {
        // A, R, G, B like the vector of the color
        Span<float> components = stackalloc float[4];
        Span<bool> found = stackalloc bool[4];

        while (reader.Read() && (reader.TokenType != JsonTokenType.EndObject))
        {
            string name = reader.GetString() ?? string.Empty;
            int index = name switch
            {
                "a" or "A" => 0,
                "r" or "R" => 1,
                "g" or "G" => 2,
                "b" or "B" => 3,
                _ => throw new JsonException($"Unknown color component '{name}'. Expected 'a', 'r', 'g' and 'b'.")
            };

            if (found[index]) throw new JsonException($"The color component '{name}' is set twice.");

            reader.Read();
            if (reader.TokenType != JsonTokenType.Number) throw new JsonException($"The color component '{name}' has to be a number, got {reader.TokenType}.");

            components[index] = reader.GetSingle();
            found[index] = true;
        }

        if (found.Contains(false)) throw new JsonException("A color needs all components 'a', 'r', 'g' and 'b'.");

        return new Color(components[0], components[1], components[2], components[3]);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Color value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (Color.FromColor(value.ToColorBGRA()) == value)
        {
            writer.WriteStringValue(value.ToString());
            return;
        }

        writer.WriteStartObject();
        writer.WriteNumber("a", value.A);
        writer.WriteNumber("r", value.R);
        writer.WriteNumber("g", value.G);
        writer.WriteNumber("b", value.B);
        writer.WriteEndObject();
    }

    #endregion
}
