using RGB.NET.Core;

namespace RGB.NET.Devices.Asus;

/// <inheritdoc cref="AsusRGBDevice" />
/// <summary>
/// Represents an Asus mouse.
/// </summary>
public sealed class AsusMouseRGBDevice : AsusRGBDevice, IMouse
{
    #region Constructors

    internal AsusMouseRGBDevice(AsusDeviceDescriptor descriptor, string deviceName, AsusUpdateQueue queue)
        : base(descriptor, new AsusRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
