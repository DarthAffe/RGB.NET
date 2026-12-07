using RGB.NET.Core;

namespace RGB.NET.Devices.Logitech;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a Logitech-<see cref="IRGBDevice" />.
/// </summary>
public sealed class LogitechRGBDeviceInfo : IRGBDeviceInfo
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
    /// Gets a flag that describes device capabilities. (<see cref="LogitechDeviceCaps" />)
    /// </summary>
    public LogitechDeviceCaps DeviceCaps { get; }

    /// <summary>
    /// Gets the amount of zones the <see cref="LogitechRGBDevice"/> is able to control (0 for single-color and per-key devices)
    /// </summary>
    public int Zones { get; }

    /// <summary>
    /// Gets the zone at which LEDs start being mapped
    /// </summary>
    public int ZoneOffset { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="LogitechRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal LogitechRGBDeviceInfo(LogitechDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.UsbId = descriptor.UsbId;

        if (descriptor.Data is LogitechZoneData zone)
        {
            this.DeviceCaps = LogitechDeviceCaps.DeviceRGB;
            this.Zones = zone.Zones;
            this.ZoneOffset = zone.ZoneOffset;
        }
        else
            this.DeviceCaps = descriptor.Data is LogitechPerKeyData ? LogitechDeviceCaps.PerKeyRGB : LogitechDeviceCaps.DeviceRGB;
    }

    #endregion
}
