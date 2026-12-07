using RGB.NET.Core;

namespace RGB.NET.Devices.PlayStation;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a <see cref="PlayStationRGBDevice" />.
/// </summary>
public sealed class PlayStationRGBDeviceInfo : IRGBDeviceInfo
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
    /// Gets the type of the controller.
    /// </summary>
    public PlayStationControllerType ControllerType { get; }

    /// <summary>
    /// Gets the connection of the controller.
    /// </summary>
    public PlayStationTransport Transport { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="PlayStationRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the controller.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal PlayStationRGBDeviceInfo(PlayStationDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.UsbId = descriptor.UsbId;
        this.ControllerType = descriptor.ControllerType;
        this.Transport = descriptor.Transport;
    }

    #endregion
}
