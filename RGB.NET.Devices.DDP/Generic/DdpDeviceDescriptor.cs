using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.DDP;

/// <inheritdoc />
/// <summary>
/// Represents the description of a device controlled through DDP.
/// </summary>
/// <remarks>
/// The hardware key is the address of the receiver and the first LED of the device on it, for example "address:wled-desk.local:4048:0".
/// </remarks>
public sealed record DdpDeviceDescriptor : DeviceDescriptor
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
    /// Gets the index of the first LED of the device on the receiver.
    /// </summary>
    public int Offset { get; }

    /// <summary>
    /// Gets the number of LEDs of the device.
    /// </summary>
    public int LedCount { get; }

    /// <summary>
    /// Gets the receiver the device is sent to.
    /// </summary>
    internal DdpReceiver Receiver { get; }

    #endregion

    #region Constructors

    internal DdpDeviceDescriptor(string provider, DdpDeviceDefinition definition, DdpReceiver receiver)
        : base(new DeviceId(provider, $"address:{definition.Hostname.ToLowerInvariant()}:{definition.Port}:{definition.Offset}"), definition.DeviceType, definition.Manufacturer, definition.Model)
    {
        this.Hostname = definition.Hostname;
        this.Port = definition.Port;
        this.Offset = definition.Offset;
        this.LedCount = definition.LedCount;
        this.Receiver = receiver;

        LedSignature = LedSetSignature.From([.. Enumerable.Range(0, LedCount).Select(x => LedId.LedStripe1 + x)]);
    }

    #endregion
}
