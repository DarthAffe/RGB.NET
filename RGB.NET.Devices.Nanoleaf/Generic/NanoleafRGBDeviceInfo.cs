using RGB.NET.Core;

namespace RGB.NET.Devices.Nanoleaf;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a Nanoleaf-<see cref="IRGBDevice" />.
/// </summary>
public sealed class NanoleafRGBDeviceInfo : IRGBDeviceInfo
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
    /// Gets the serial number of the device.
    /// </summary>
    /// <remarks>
    /// <c>null</c> if the device did not report one.
    /// </remarks>
    public string? SerialNumber { get; }

    /// <summary>
    /// Gets the model number of the device, like "NL22" for Light Panels or "NL29" for Canvas.
    /// </summary>
    public string ModelNumber { get; }

    /// <summary>
    /// Gets the version of the firmware of the device.
    /// </summary>
    public string FirmwareVersion { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="NanoleafRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal NanoleafRGBDeviceInfo(NanoleafDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.Address = descriptor.Address;
        this.SerialNumber = descriptor.SerialNumber;
        this.ModelNumber = descriptor.ModelNumber;
        this.FirmwareVersion = descriptor.FirmwareVersion;
    }

    #endregion
}
