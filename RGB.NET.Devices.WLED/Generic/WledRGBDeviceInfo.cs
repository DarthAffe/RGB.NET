using RGB.NET.Core;

namespace RGB.NET.Devices.WLED;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a WLED-<see cref="IRGBDevice" />.
/// </summary>
public sealed class WledRGBDeviceInfo : IRGBDeviceInfo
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
    /// Gets the configured address of the device.
    /// </summary>
    public string Address { get; }

    /// <summary>
    /// Gets the MAC address of the device as 12 lowercase hex digits.
    /// </summary>
    /// <remarks>
    /// <c>null</c> if the device did not report one.
    /// </remarks>
    public string? MacAddress { get; }

    /// <summary>
    /// Gets the width of the 2D matrix in LEDs.
    /// </summary>
    /// <remarks>
    /// 0 if the device is not set up as 2D matrix.
    /// </remarks>
    public int MatrixWidth { get; }

    /// <summary>
    /// Gets the height of the 2D matrix in LEDs.
    /// </summary>
    /// <remarks>
    /// 0 if the device is not set up as 2D matrix.
    /// </remarks>
    public int MatrixHeight { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="WledRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal WledRGBDeviceInfo(WledDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.Address = descriptor.Address;
        this.MacAddress = descriptor.MacAddress;
        this.MatrixWidth = descriptor.MatrixWidth;
        this.MatrixHeight = descriptor.MatrixHeight;
    }

    #endregion
}
