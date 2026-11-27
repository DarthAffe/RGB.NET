using RGB.NET.Core;

namespace RGB.NET.Devices.Debug;

/// <inheritdoc />
/// <summary>
/// Represents device information for a <see cref="DebugRGBDevice"/>.
/// </summary>
public sealed class DebugRGBDeviceInfo : IRGBDeviceInfo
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

    #endregion

    #region Constructors

    internal DebugRGBDeviceInfo(DebugDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
    }

    #endregion
}
