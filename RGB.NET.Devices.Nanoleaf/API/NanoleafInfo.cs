using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace RGB.NET.Devices.Nanoleaf;

/// <summary>
/// Represents the part of the data a Nanoleaf-device returns for 'GET /api/v1/{auth_token}/' the provider uses.
/// </summary>
internal sealed class NanoleafInfo
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the name of the device set in the Nanoleaf app.
    /// </summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>
    /// Gets or sets the serial number of the device.
    /// </summary>
    [JsonPropertyName("serialNo")]
    public string SerialNumber { get; set; } = "";

    /// <summary>
    /// Gets or sets the manufacturer of the device.
    /// </summary>
    [JsonPropertyName("manufacturer")]
    public string Manufacturer { get; set; } = "";

    /// <summary>
    /// Gets or sets the version of the firmware, like "1.5.0".
    /// </summary>
    [JsonPropertyName("firmwareVersion")]
    public string FirmwareVersion { get; set; } = "";

    /// <summary>
    /// Gets or sets the model number of the device, like "NL22" for Light Panels or "NL29" for Canvas.
    /// </summary>
    [JsonPropertyName("model")]
    public string Model { get; set; } = "";

    /// <summary>
    /// Gets or sets the state of the device.
    /// </summary>
    [JsonPropertyName("state")]
    public NanoleafState State { get; set; } = new();

    /// <summary>
    /// Gets or sets the effects of the device.
    /// </summary>
    [JsonPropertyName("effects")]
    public NanoleafEffects Effects { get; set; } = new();

    /// <summary>
    /// Gets or sets the layout of the panels.
    /// </summary>
    [JsonPropertyName("panelLayout")]
    public NanoleafPanelLayout PanelLayout { get; set; } = new();

    #endregion
}

/// <summary>
/// Represents the state of a Nanoleaf-device.
/// </summary>
internal sealed class NanoleafState
{
    /// <summary>
    /// Gets or sets a value indicating whether the device is on.
    /// </summary>
    [JsonPropertyName("on")]
    public NanoleafSwitch On { get; set; } = new();

    /// <summary>
    /// Gets or sets the hue from 0 to 360.
    /// </summary>
    [JsonPropertyName("hue")]
    public NanoleafLevel Hue { get; set; } = new();

    /// <summary>
    /// Gets or sets the saturation from 0 to 100.
    /// </summary>
    [JsonPropertyName("sat")]
    public NanoleafLevel Saturation { get; set; } = new();

    /// <summary>
    /// Gets or sets the color temperature in kelvin.
    /// </summary>
    [JsonPropertyName("ct")]
    public NanoleafLevel ColorTemperature { get; set; } = new();

    /// <summary>
    /// Gets or sets what the device shows: "effect", "hs" for the hue and saturation or "ct" for the color temperature.
    /// </summary>
    [JsonPropertyName("colorMode")]
    public string ColorMode { get; set; } = "";
}

/// <summary>
/// Represents a value that is on or off.
/// </summary>
internal sealed class NanoleafSwitch
{
    /// <summary>
    /// Gets or sets a value indicating whether it is on.
    /// </summary>
    [JsonPropertyName("value")]
    public bool Value { get; set; }
}

/// <summary>
/// Represents a number of the state.
/// </summary>
/// <remarks>
/// The device also reports the range as "min" and "max", they are not read.
/// </remarks>
internal sealed class NanoleafLevel
{
    /// <summary>
    /// Gets or sets the value.
    /// </summary>
    [JsonPropertyName("value")]
    public int Value { get; set; }
}

/// <summary>
/// Represents the effects of a Nanoleaf-device.
/// </summary>
internal sealed class NanoleafEffects
{
    /// <summary>
    /// Gets or sets the name of the selected effect.
    /// </summary>
    /// <remarks>
    /// Names in asterisks are reserved, like "*Solid*" for a single color.
    /// </remarks>
    [JsonPropertyName("select")]
    public string Select { get; set; } = "";
}

/// <summary>
/// Represents the layout of the panels of a Nanoleaf-device.
/// </summary>
internal sealed class NanoleafPanelLayout
{
    /// <summary>
    /// Gets or sets the rotation of the whole layout set in the Nanoleaf app, in degrees.
    /// </summary>
    [JsonPropertyName("globalOrientation")]
    public NanoleafLevel GlobalOrientation { get; set; } = new();

    /// <summary>
    /// Gets or sets the panels.
    /// </summary>
    [JsonPropertyName("layout")]
    public NanoleafLayout Layout { get; set; } = new();
}

/// <summary>
/// Represents the panels of a Nanoleaf-device.
/// </summary>
internal sealed class NanoleafLayout
{
    /// <summary>
    /// Gets or sets the position of every panel.
    /// </summary>
    [JsonPropertyName("positionData")]
    public List<NanoleafPanelPosition> PositionData { get; set; } = [];
}

/// <summary>
/// Represents the position of a panel of a Nanoleaf-device.
/// </summary>
internal sealed class NanoleafPanelPosition
{
    /// <summary>
    /// Gets or sets the id of the panel, the stream addresses the panel with it.
    /// </summary>
    [JsonPropertyName("panelId")]
    public int PanelId { get; set; }

    /// <summary>
    /// Gets or sets the x coordinate of the centroid of the panel.
    /// </summary>
    [JsonPropertyName("x")]
    public float X { get; set; }

    /// <summary>
    /// Gets or sets the y coordinate of the centroid of the panel, the y axis points up.
    /// </summary>
    [JsonPropertyName("y")]
    public float Y { get; set; }

    /// <summary>
    /// Gets or sets the orientation of the panel in degrees, measured counter clockwise.
    /// </summary>
    [JsonPropertyName("o")]
    public float Orientation { get; set; }

    /// <summary>
    /// Gets or sets the type of the shape of the panel.
    /// </summary>
    [JsonPropertyName("shapeType")]
    public int ShapeType { get; set; }
}

/// <summary>
/// Represents the endpoint Light Panels return when the external control is started.
/// </summary>
internal sealed class NanoleafStreamControl
{
    /// <summary>
    /// Gets or sets the IP address the stream is sent to.
    /// </summary>
    [JsonPropertyName("streamControlIpAddr")]
    public string? Address { get; set; }

    /// <summary>
    /// Gets or sets the UDP port the stream is sent to.
    /// </summary>
    [JsonPropertyName("streamControlPort")]
    public int Port { get; set; }
}

/// <summary>
/// Represents the answer to the request for an auth token.
/// </summary>
internal sealed class NanoleafAuthToken
{
    /// <summary>
    /// Gets or sets the auth token.
    /// </summary>
    [JsonPropertyName("auth_token")]
    public string? Token { get; set; }
}

/// <summary>
/// Represents a change of the state of a Nanoleaf-device. Values that are <c>null</c> are not changed.
/// </summary>
internal sealed class NanoleafStateRequest
{
    /// <summary>
    /// Gets or sets a value indicating whether the device is switched on.
    /// </summary>
    [JsonPropertyName("on")]
    public NanoleafSwitch? On { get; set; }

    /// <summary>
    /// Gets or sets the hue from 0 to 360.
    /// </summary>
    [JsonPropertyName("hue")]
    public NanoleafLevel? Hue { get; set; }

    /// <summary>
    /// Gets or sets the saturation from 0 to 100.
    /// </summary>
    [JsonPropertyName("sat")]
    public NanoleafLevel? Saturation { get; set; }

    /// <summary>
    /// Gets or sets the color temperature in kelvin.
    /// </summary>
    [JsonPropertyName("ct")]
    public NanoleafLevel? ColorTemperature { get; set; }
}

/// <summary>
/// Represents a request to the effects of a Nanoleaf-device.
/// </summary>
internal sealed class NanoleafEffectsRequest
{
    /// <summary>
    /// Gets or sets the name of the effect to select.
    /// </summary>
    [JsonPropertyName("select")]
    public string? Select { get; set; }

    /// <summary>
    /// Gets or sets the command to write.
    /// </summary>
    [JsonPropertyName("write")]
    public NanoleafEffectCommand? Write { get; set; }
}

/// <summary>
/// Represents a command written to the effects of a Nanoleaf-device.
/// </summary>
internal sealed class NanoleafEffectCommand
{
    /// <summary>
    /// Gets or sets the command, like "display".
    /// </summary>
    [JsonPropertyName("command")]
    public string Command { get; set; } = "";

    /// <summary>
    /// Gets or sets the type of the animation, like "extControl".
    /// </summary>
    [JsonPropertyName("animType")]
    public string AnimationType { get; set; } = "";

    /// <summary>
    /// Gets or sets the version of the stream of the external control.
    /// </summary>
    [JsonPropertyName("extControlVersion")]
    public string? ExternalControlVersion { get; set; }
}

/// <summary>
/// Represents the source generated serializer of the Nanoleaf Open API.
/// </summary>
[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(NanoleafInfo))]
[JsonSerializable(typeof(NanoleafStreamControl))]
[JsonSerializable(typeof(NanoleafAuthToken))]
[JsonSerializable(typeof(NanoleafStateRequest))]
[JsonSerializable(typeof(NanoleafEffectsRequest))]
internal sealed partial class NanoleafJsonContext : JsonSerializerContext;
