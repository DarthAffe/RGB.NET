using RGB.NET.Core;

namespace RGB.NET.Devices.Wooting;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a Wooting-<see cref="IRGBDevice" />.
/// </summary>
public class WootingRGBDeviceInfo : IRGBDeviceInfo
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
    /// Gets the type of the device as reported by Wooting.
    /// </summary>
    public WootingDeviceType WootingDeviceType { get; }

    /// <summary>
    /// Gets the serial number of the device, <c>null</c> if it is not known.
    /// </summary>
    /// <remarks>
    /// Only the gRPC-service reports it.
    /// </remarks>
    public string? SerialNumber { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="WootingRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal WootingRGBDeviceInfo(WootingDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.WootingDeviceType = descriptor.WootingDeviceType;
        this.SerialNumber = (descriptor as WootingGrpcDeviceDescriptor)?.SerialNumber;
    }

    #endregion
}
