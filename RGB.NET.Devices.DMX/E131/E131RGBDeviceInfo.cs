using RGB.NET.Core;

namespace RGB.NET.Devices.DMX.E131;

/// <inheritdoc />
/// <summary>
/// Represents the information of a <see cref="E131RGBDevice"/>.
/// </summary>
public sealed class E131RGBDeviceInfo : IRGBDeviceInfo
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
    /// Gets the universe of the device.
    /// </summary>
    public int Universe { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="E131RGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal E131RGBDeviceInfo(E131DeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.Hostname = descriptor.Hostname;
        this.Port = descriptor.Port;
        this.Universe = descriptor.Universe;
    }

    #endregion
}
