using RGB.NET.Core;

namespace RGB.NET.Devices.PicoPi;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a <see cref="PicoPiRGBDevice" />.
/// </summary>
public sealed class PicoPiRGBDeviceInfo : IRGBDeviceInfo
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
    /// Gets the Id of the board.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the version of the device firmware, the major version in the high byte (0x0200 is 2.0).
    /// </summary>
    public int Version { get; }

    /// <summary>
    /// Gets the channel this device is using.
    /// </summary>
    public int Channel { get; }

    /// <summary>
    /// Gets the amount of LEDs on this device.
    /// </summary>
    public int LedCount { get; }

    /// <summary>
    /// Gets the pin this device is using.
    /// </summary>
    public int Pin { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="PicoPiRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal PicoPiRGBDeviceInfo(PicoPiDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.UsbId = descriptor.UsbId;
        this.Id = descriptor.BoardId;
        this.Version = descriptor.Version;
        this.Channel = descriptor.Channel;
        this.LedCount = descriptor.LedCount;
        this.Pin = descriptor.Pin;
    }

    #endregion
}
