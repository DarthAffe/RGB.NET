using RGB.NET.Core;

namespace RGB.NET.Devices.DynamicLighting;

/// <inheritdoc />
/// <summary>
/// Represents the information for a Dynamic-Lighting-<see cref="IRGBDevice" />.
/// </summary>
public sealed class DynamicLightingDeviceInfo : IRGBDeviceInfo
{
    #region Properties & Fields

    /// <inheritdoc />
    public RGBDeviceType DeviceType { get; }

    /// <inheritdoc />
    public string DeviceName { get; }

    /// <inheritdoc />
    public string Manufacturer { get; }

    /// <inheritdoc />
    /// <remarks>
    /// It is the name Windows shows for the device.
    /// </remarks>
    public string Model { get; }

    /// <summary>
    /// Gets the kind of the device as the proxy reports it, like "keyboard" or "chassis".
    /// </summary>
    public string Kind { get; }

    /// <summary>
    /// Gets the USB/HID vendor id.
    /// </summary>
    public int VendorId { get; }

    /// <summary>
    /// Gets the USB/HID product id.
    /// </summary>
    public int ProductId { get; }

    /// <summary>
    /// Gets the hardware version (USB bcdDevice).
    /// </summary>
    public int HardwareVersion { get; }

    /// <summary>
    /// Gets the Windows device interface id of the device.
    /// </summary>
    public string InterfaceId { get; }

    #endregion

    #region Constructors

    /// <summary>
    /// Initializes a new instance of the <see cref="DynamicLightingDeviceInfo"/> class.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal DynamicLightingDeviceInfo(DynamicLightingDeviceDescriptor descriptor, string deviceName)
    {
        this.DeviceType = descriptor.DeviceType;
        this.DeviceName = deviceName;
        this.Manufacturer = descriptor.Manufacturer;
        this.Model = descriptor.Model;
        this.Kind = descriptor.Kind;
        this.VendorId = descriptor.VendorId;
        this.ProductId = descriptor.ProductId;
        this.HardwareVersion = descriptor.HardwareVersion;
        this.InterfaceId = descriptor.InterfaceId;
    }

    #endregion
}
