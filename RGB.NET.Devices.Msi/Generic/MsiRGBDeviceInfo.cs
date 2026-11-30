using RGB.NET.Core;

namespace RGB.NET.Devices.Msi;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a MSI-<see cref="IRGBDevice" />.
/// </summary>
public class MsiRGBDeviceInfo : IRGBDeviceInfo
{
    #region Properties & Fields

    /// <inheritdoc />
    public RGBDeviceType DeviceType { get; }

    /// <summary>
    /// Gets the internal type of the <see cref="IRGBDevice"/>.
    /// </summary>
    public string MsiDeviceType { get; }

    /// <inheritdoc />
    public string DeviceName { get; }

    /// <inheritdoc />
    public string Manufacturer { get; }

    /// <inheritdoc />
    public string Model { get; }

    /// <summary>
    /// Gets the amount of LEDs this device contains.
    /// </summary>
    public int LedCount { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="MsiRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal MsiRGBDeviceInfo(MsiDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.MsiDeviceType = descriptor.MsiDeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.LedCount = descriptor.LedCount;
    }

    #endregion
}
