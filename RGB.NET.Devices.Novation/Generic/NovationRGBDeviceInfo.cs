using RGB.NET.Core;

namespace RGB.NET.Devices.Novation;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a Novation-<see cref="IRGBDevice" />.
/// </summary>
public class NovationRGBDeviceInfo : IRGBDeviceInfo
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
    /// Gets the Novation device.
    /// </summary>
    public NovationDevices NovationDevice { get; }

    /// <summary>
    /// Gets the <see cref="NovationColorCapabilities"/> of the <see cref="IRGBDevice"/>.
    /// </summary>
    public NovationColorCapabilities ColorCapabilities { get; }

    /// <summary>
    /// Gets the name of the MIDI output port of the <see cref="IRGBDevice"/> when it was found.
    /// </summary>
    public string PortName { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="NovationRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal NovationRGBDeviceInfo(NovationDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.NovationDevice = descriptor.NovationDevice;
        this.ColorCapabilities = descriptor.ColorCapabilities;
        this.PortName = descriptor.PortName;
    }

    #endregion
}
