using RGB.NET.Core;

namespace RGB.NET.Devices.DDP;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a DDP-<see cref="IRGBDevice" />.
/// </summary>
public sealed class DdpRGBDeviceInfo : IRGBDeviceInfo
{
    #region Properties & Fields

    /// <inheritdoc />
    public RGBDeviceType DeviceType { get; }

    /// <inheritdoc />
    public string DeviceName { get; }

    /// <inheritdoc />
    public string Manufacturer { get; }

    /// <inheritdoc />
    public string Model { get; }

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

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="DdpRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal DdpRGBDeviceInfo(DdpDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.Hostname = descriptor.Hostname;
        this.Port = descriptor.Port;
        this.Offset = descriptor.Offset;
    }

    #endregion
}
