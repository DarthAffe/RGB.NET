using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Converts a <see cref="DeviceId"/> to and from its string representation "Provider:HardwareKey".
/// </summary>
/// <remarks>
/// It is used for values and dictionary keys. <c>default(DeviceId)</c> is written as <c>null</c> and cannot be a dictionary key.
/// </remarks>
public sealed class DeviceIdJsonConverter : JsonConverter<DeviceId>
{
    #region Properties & Fields

    /// <inheritdoc />
    public override bool HandleNull => true;

    #endregion

    #region Methods

    /// <inheritdoc />
    public override DeviceId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        => reader.TokenType switch
        {
            JsonTokenType.Null => default,
            JsonTokenType.String => Parse(reader.GetString()),
            _ => throw new JsonException($"Expected a device id as string 'Provider:HardwareKey', got {reader.TokenType}.")
        };

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, DeviceId value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value == default)
            writer.WriteNullValue();
        else
            writer.WriteStringValue(value.ToString());
    }

    /// <inheritdoc />
    public override DeviceId ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => Parse(reader.GetString());

    /// <inheritdoc />
    public override void WriteAsPropertyName(Utf8JsonWriter writer, DeviceId value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value == default) throw new JsonException("default(DeviceId) is not a valid id and cannot be a property name.");

        writer.WritePropertyName(value.ToString());
    }

    private static DeviceId Parse(string? value)
        => DeviceId.TryParse(value, out DeviceId id) ? id : throw new JsonException($"'{value}' is not a valid device id. Expected 'Provider:HardwareKey'.");

    #endregion
}
