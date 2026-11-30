using RGB.NET.Core;

namespace RGB.NET.Devices.Asus;

/// <inheritdoc cref="AsusRGBDevice" />
/// <summary>
/// Represents an Asus keyboard.
/// </summary>
public sealed class AsusKeyboardRGBDevice : AsusRGBDevice, IKeyboard
{
    #region Properties & Fields

    IKeyboardDeviceInfo IKeyboard.DeviceInfo => (IKeyboardDeviceInfo)DeviceInfo;

    #endregion

    #region Constructors

    internal AsusKeyboardRGBDevice(AsusDeviceDescriptor descriptor, string deviceName, AsusUpdateQueue queue)
        : base(descriptor, new AsusKeyboardRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
