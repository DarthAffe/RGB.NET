using RGB.NET.Core;

namespace RGB.NET.Devices.SteelSeries;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a SteelSeries-<see cref="IRGBDevice" />.
/// </summary>
public sealed class SteelSeriesRGBDeviceInfo : IRGBDeviceInfo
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

    /// <inheritdoc />
    public UsbId? UsbId { get; }

    /// <summary>
    /// Gets the type of this device used in the SDK.
    /// </summary>
    public SteelSeriesDeviceType SteelSeriesDeviceType { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="SteelSeriesRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal SteelSeriesRGBDeviceInfo(SteelSeriesDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.UsbId = descriptor.UsbId;
        this.SteelSeriesDeviceType = descriptor.SteelSeriesDeviceType;
    }

    #endregion
}
