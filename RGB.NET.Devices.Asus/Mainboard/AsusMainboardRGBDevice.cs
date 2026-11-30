using RGB.NET.Core;

namespace RGB.NET.Devices.Asus;

/// <inheritdoc cref="AsusRGBDevice" />
/// <summary>
/// Represents an Asus mainboard.
/// </summary>
public sealed class AsusMainboardRGBDevice : AsusRGBDevice, IMainboard
{
    #region Constructors

    internal AsusMainboardRGBDevice(AsusDeviceDescriptor descriptor, string deviceName, AsusUpdateQueue queue)
        : base(descriptor, new AsusRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
