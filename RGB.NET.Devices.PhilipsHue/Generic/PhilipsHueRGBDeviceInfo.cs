using RGB.NET.Core;

namespace RGB.NET.Devices.PhilipsHue;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a Philips Hue-<see cref="IRGBDevice" />.
/// </summary>
public sealed class PhilipsHueRGBDeviceInfo : IRGBDeviceInfo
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
    /// Gets the configured address of the bridge.
    /// </summary>
    public string Address { get; }

    /// <summary>
    /// Gets the id of the bridge, like "001788fffe4a5b6c".
    /// </summary>
    public string BridgeId { get; }

    /// <summary>
    /// Gets the id of the entertainment configuration.
    /// </summary>
    public string EntertainmentConfigurationId { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="PhilipsHueRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal PhilipsHueRGBDeviceInfo(PhilipsHueDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.Address = descriptor.Address;
        this.BridgeId = descriptor.BridgeId;
        this.EntertainmentConfigurationId = descriptor.EntertainmentConfigurationId;
    }

    #endregion
}
