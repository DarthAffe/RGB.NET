using System.Text.Json.Serialization;

namespace RGB.NET.Devices.WLED;

/// <summary>
/// Represents the part of the data returned by the 'info' endpoint of a WLED-device the provider uses.
/// </summary>
internal sealed class WledInfo
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the name of the device set in WLED.
    /// </summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>
    /// Gets or sets the brand of the firmware, "WLED" if it is not a fork.
    /// </summary>
    [JsonPropertyName("brand")]
    public string Brand { get; set; } = "";

    /// <summary>
    /// Gets or sets the MAC address of the device as 12 hex digits.
    /// </summary>
    [JsonPropertyName("mac")]
    public string MacAddress { get; set; } = "";

    /// <summary>
    /// Gets or sets the version of the firmware, like "0.15.0" or "0.15.0-b6".
    /// </summary>
    [JsonPropertyName("ver")]
    public string Version { get; set; } = "";

    /// <summary>
    /// Gets or sets the information about the LEDs.
    /// </summary>
    [JsonPropertyName("leds")]
    public LedsInfo Leds { get; set; } = new();

    #endregion

    /// <summary>
    /// Represents the information about the LEDs of a WLED-device.
    /// </summary>
    public sealed class LedsInfo
    {
        /// <summary>
        /// Gets or sets the number of LEDs.
        /// </summary>
        [JsonPropertyName("count")]
        public int Count { get; set; }

        /// <summary>
        /// Gets or sets the size of the 2D matrix.
        /// </summary>
        /// <remarks>
        /// <c>null</c> if the device is not set up as 2D matrix.
        /// </remarks>
        [JsonPropertyName("matrix")]
        public MatrixInfo? Matrix { get; set; }
    }

    /// <summary>
    /// Represents the size of the 2D matrix of a WLED-device.
    /// </summary>
    public sealed class MatrixInfo
    {
        /// <summary>
        /// Gets or sets the width of the matrix in LEDs.
        /// </summary>
        [JsonPropertyName("w")]
        public int Width { get; set; }

        /// <summary>
        /// Gets or sets the height of the matrix in LEDs.
        /// </summary>
        [JsonPropertyName("h")]
        public int Height { get; set; }
    }
}

/// <summary>
/// Represents the source generated serializer of the WLED-JSON-API.
/// </summary>
[JsonSerializable(typeof(WledInfo))]
internal sealed partial class WledJsonContext : JsonSerializerContext;
