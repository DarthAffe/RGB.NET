using System;
using System.Collections.Generic;
using System.Text;
using RGB.NET.Core;
using RGB.NET.Devices.DMX.E131;

namespace RGB.NET.Devices.DMX;

/// <inheritdoc />
/// <summary>
/// Represents the options of the <see cref="DMXDeviceProvider"/>.
/// </summary>
public sealed class DMXDeviceProviderOptions : RGBDeviceProviderOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets the devices the provider loads.
    /// </summary>
    /// <remarks>
    /// DMX-devices are not discovered, every device needs a definition.
    /// The host names are resolved again every <see cref="DeviceWatchOptions.PollInterval"/>, so a receiver whose address changed is found again.
    /// </remarks>
    public List<E131DMXDeviceDefinition> DeviceDefinitions { get; set; } = [];

    /// <summary>
    /// Gets or sets the CID identifying the provider as source to the receivers.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> every provider uses a random one.
    /// </remarks>
    public Guid? Cid { get; set; }

    /// <summary>
    /// Gets or sets the name the receivers show for the provider, up to 63 UTF-8 bytes.
    /// </summary>
    public string SourceName { get; set; } = "RGB.NET";

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override RGBDeviceProviderOptions Clone()
    {
        DMXDeviceProviderOptions clone = (DMXDeviceProviderOptions)base.Clone();
        clone.DeviceDefinitions = DeviceDefinitions == null ? null! : [.. DeviceDefinitions];
        return clone;
    }

    /// <inheritdoc />
    protected override void Validate()
    {
        base.Validate();

        if (DeviceDefinitions == null) throw Invalid($"{nameof(DeviceDefinitions)} cannot be null.");
        if (SourceName == null) throw Invalid($"{nameof(SourceName)} cannot be null.");
        if (Encoding.UTF8.GetByteCount(SourceName) > E131Packet.MAX_SOURCE_NAME_BYTES) throw Invalid($"{nameof(SourceName)} cannot be longer than {E131Packet.MAX_SOURCE_NAME_BYTES} UTF-8 bytes.");

        // The devices of a universe are sent in one packet, a channel used twice would show only one of them
        Dictionary<(string Hostname, int Port, int Universe), HashSet<int>> usedChannels = [];
        foreach (E131DMXDeviceDefinition definition in DeviceDefinitions)
        {
            if (definition == null) throw Invalid($"{nameof(DeviceDefinitions)} cannot contain null.");

            definition.Validate();

            (string, int, int) universe = (definition.Hostname.ToLowerInvariant(), definition.Port, definition.Universe);
            if (!usedChannels.TryGetValue(universe, out HashSet<int>? used))
                usedChannels.Add(universe, used = []);

            HashSet<int> channels = [];
            foreach (E131Led led in definition.Leds)
                foreach (E131Channel channel in led.Channels)
                    channels.Add(channel.Channel);

            if (used.Overlaps(channels)) throw Invalid($"The device '{definition.Model}' uses channels of universe {definition.Universe} at '{definition.Hostname}' that another device uses already.");
            used.UnionWith(channels);
        }
    }

    private static ArgumentException Invalid(string message) => new($"Invalid provider options: {message}");

    #endregion
}
