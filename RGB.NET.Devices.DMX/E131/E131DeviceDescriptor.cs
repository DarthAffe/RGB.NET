using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.DMX.E131;

/// <inheritdoc />
/// <summary>
/// Represents the description of a device controlled through E1.31.
/// </summary>
/// <remarks>
/// The hardware key is the address of the receiver, the universe and the first channel of the device, for example "address:dmx-node.local:5568:1:0".
/// </remarks>
public sealed record E131DeviceDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    /// <summary>
    /// Gets the host name or IP address of the receiver.
    /// </summary>
    public string Hostname { get; }

    /// <summary>
    /// Gets the port of the receiver.
    /// </summary>
    public int Port { get; }

    /// <summary>
    /// Gets the universe of the device.
    /// </summary>
    public int Universe { get; }

    /// <summary>
    /// Gets the LEDs of the device.
    /// </summary>
    internal ImmutableArray<E131Led> Leds { get; }

    /// <summary>
    /// Gets the universe the device writes its channels into.
    /// </summary>
    internal E131Universe Target { get; }

    #endregion

    #region Constructors

    internal E131DeviceDescriptor(string provider, E131DMXDeviceDefinition definition, E131Universe target)
        : base(new DeviceId(provider, GetHardwareKey(definition)), definition.DeviceType, definition.Manufacturer, definition.Model)
    {
        this.Hostname = definition.Hostname;
        this.Port = definition.Port;
        this.Universe = definition.Universe;
        this.Leds = [.. definition.Leds];
        this.Target = target;
    }

    #endregion

    #region Methods

    // the devices of a universe don't share channels, so the first one tells them apart
    private static string GetHardwareKey(E131DMXDeviceDefinition definition)
        => $"address:{definition.Hostname.ToLowerInvariant()}:{definition.Port}:{definition.Universe}:{definition.Leds.SelectMany(x => x.Channels).Min(x => x.Channel)}";

    #endregion
}
