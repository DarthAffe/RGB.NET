using RGB.NET.Core;

namespace RGB.NET.Devices.Asus;

/// <inheritdoc cref="AsusRGBDevice" />
/// <summary>
/// Represents an Asus device that is otherwise not handled by a more specific helper, like LED strips.
/// </summary>
public sealed class AsusUnspecifiedRGBDevice : AsusRGBDevice, IUnknownDevice
{
    #region Constructors

    internal AsusUnspecifiedRGBDevice(AsusDeviceDescriptor descriptor, string deviceName, AsusUpdateQueue queue)
        : base(descriptor, new AsusRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
