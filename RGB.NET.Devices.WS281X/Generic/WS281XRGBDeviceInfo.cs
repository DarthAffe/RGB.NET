using RGB.NET.Core;

namespace RGB.NET.Devices.WS281X;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a <see cref="WS281XRGBDevice" />.
/// </summary>
// ReSharper disable once InconsistentNaming
public sealed class WS281XRGBDeviceInfo : IRGBDeviceInfo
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
    /// Gets the serial port or host name of the controller.
    /// </summary>
    public string Address { get; }

    /// <summary>
    /// Gets the channel of the controller the stripe is attached to. For Bitwizard-controllers it's the pin.
    /// </summary>
    public int Channel { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="WS281XRGBDeviceInfo"/>.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal WS281XRGBDeviceInfo(WS281XDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.Address = descriptor.Address;
        this.Channel = descriptor.Channel;
    }

    #endregion
}
