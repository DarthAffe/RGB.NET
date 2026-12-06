using RGB.NET.Core;

namespace RGB.NET.Devices.OpenRGB;

/// <inheritdoc />
/// <summary>
/// Represents the information for an OpenRGB-<see cref="IRGBDevice" />.
/// </summary>
public sealed class OpenRGBDeviceInfo : IRGBDeviceInfo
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
    /// Gets the key of the server the device belongs to.
    /// </summary>
    /// <remarks>
    /// See <see cref="OpenRGBServerDefinition.Key"/>.
    /// </remarks>
    public string ServerKey { get; }

    /// <summary>
    /// Gets the description of the controller as reported by OpenRGB.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Gets the version of the controller as reported by OpenRGB, usually the firmware version.
    /// </summary>
    public string Version { get; }

    /// <summary>
    /// Gets the serial of the controller as reported by OpenRGB.
    /// </summary>
    /// <remarks>
    /// It is empty for many devices.
    /// </remarks>
    public string Serial { get; }

    /// <summary>
    /// Gets the location of the controller as reported by OpenRGB.
    /// </summary>
    /// <remarks>
    /// That is the HID path, I2C address or IP of the device.
    /// </remarks>
    public string Location { get; }

    /// <summary>
    /// Gets the name of the zone if the device is a zone or a segment of a controller.
    /// </summary>
    public string? Zone { get; }

    /// <summary>
    /// Gets the name of the segment if the device is a segment of a zone.
    /// </summary>
    public string? Segment { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenRGBDeviceInfo"/> class.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal OpenRGBDeviceInfo(OpenRGBDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.ServerKey = descriptor.ServerKey;
        this.Description = descriptor.Description;
        this.Version = descriptor.Version;
        this.Serial = descriptor.Serial;
        this.Location = descriptor.Location;
        this.Zone = descriptor.Zone;
        this.Segment = descriptor.Segment;
    }

    #endregion
}
