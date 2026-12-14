using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Converts a <see cref="Rotation"/> to and from its angle in degrees.
/// </summary>
public sealed class RotationJsonConverter : JsonConverter<Rotation>
{
    #region Methods

    /// <inheritdoc />
    public override Rotation Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType == JsonTokenType.Number
               ? new Rotation(reader.GetSingle())
               : throw new JsonException($"Expected a rotation as number in degrees, got {reader.TokenType}.");

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Rotation value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.WriteNumberValue(value.Degrees);
    }

    #endregion
}
