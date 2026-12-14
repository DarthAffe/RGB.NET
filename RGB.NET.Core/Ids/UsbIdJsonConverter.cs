using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Converts a <see cref="UsbId"/> to and from its string representation "VVVV:PPPP".
/// </summary>
/// <remarks>
/// It is used for values and dictionary keys.
/// </remarks>
public sealed class UsbIdJsonConverter : JsonConverter<UsbId>
{
    #region Methods

    /// <inheritdoc />
    public override UsbId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType == JsonTokenType.String
               ? Parse(reader.GetString())
               : throw new JsonException($"Expected a USB id as string 'VVVV:PPPP', got {reader.TokenType}.");

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, UsbId value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.WriteStringValue(value.ToString());
    }

    /// <inheritdoc />
    public override UsbId ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => Parse(reader.GetString());

    /// <inheritdoc />
    public override void WriteAsPropertyName(Utf8JsonWriter writer, UsbId value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.WritePropertyName(value.ToString());
    }

    private static UsbId Parse(string? value)
        => UsbId.TryParse(value, out UsbId id) ? id : throw new JsonException($"'{value}' is not a valid USB id. Expected 'VVVV:PPPP' with 4 hexadecimal digits each.");

    #endregion
}
