using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace RGB.NET.Devices.WS281X.NodeMCU;

/// <summary>
/// Represents the data returned by the 'config' endpoint of a NodeMCU.
/// </summary>
internal sealed class NodeMCUConfig
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the channels of the controller.
    /// </summary>
    [JsonPropertyName("channels")]
    public List<ChannelConfig> Channels { get; set; } = [];

    #endregion

    #region Types

    /// <summary>
    /// Represents a channel of a NodeMCU.
    /// </summary>
    public sealed class ChannelConfig
    {
        /// <summary>
        /// Gets or sets the number of the channel.
        /// </summary>
        [JsonPropertyName("channel")]
        public int Channel { get; set; }

        /// <summary>
        /// Gets or sets the number of LEDs on the channel.
        /// </summary>
        [JsonPropertyName("leds")]
        public int Leds { get; set; }
    }

    #endregion
}

/// <summary>
/// Represents the source generated serializer of the NodeMCU sketch.
/// </summary>
[JsonSerializable(typeof(NodeMCUConfig))]
internal sealed partial class NodeMCUJsonContext : JsonSerializerContext;
