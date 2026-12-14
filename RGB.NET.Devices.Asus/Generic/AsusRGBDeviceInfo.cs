using RGB.NET.Core;

namespace RGB.NET.Devices.Asus;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for an Asus-<see cref="IRGBDevice" />.
/// </summary>
public class AsusRGBDeviceInfo : IRGBDeviceInfo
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
    /// Gets the type of the device as reported by the ASUS-SDK.
    /// </summary>
    public AsusDeviceType AsusDeviceType { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="AsusRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal AsusRGBDeviceInfo(AsusDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.AsusDeviceType = descriptor.AsusDeviceType;
    }

    #endregion
}
