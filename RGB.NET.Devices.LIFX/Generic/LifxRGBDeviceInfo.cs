using RGB.NET.Core;

namespace RGB.NET.Devices.LIFX;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a LIFX-<see cref="IRGBDevice" />.
/// </summary>
public sealed class LifxRGBDeviceInfo : IRGBDeviceInfo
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
    /// Gets the address of the device, as configured or as found by the search.
    /// </summary>
    public string Address { get; }

    /// <summary>
    /// Gets the serial number of the device as 12 lowercase hex digits.
    /// </summary>
    public string SerialNumber { get; }

    /// <summary>
    /// Gets the id of the product in the LIFX product registry.
    /// </summary>
    /// <remarks>
    /// 0 if the device did not tell.
    /// </remarks>
    public int ProductId { get; }

    /// <summary>
    /// Gets the arrangement of the zones of the device.
    /// </summary>
    public LifxZoneLayout ZoneLayout { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="LifxRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal LifxRGBDeviceInfo(LifxDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.Address = descriptor.Address;
        this.SerialNumber = descriptor.SerialNumber;
        this.ProductId = descriptor.ProductId;
        this.ZoneLayout = descriptor.ZoneLayout;
    }

    #endregion
}
