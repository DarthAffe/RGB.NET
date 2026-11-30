using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Wooting;

/// <inheritdoc cref="WootingRGBDevice" />
/// <summary>
/// Represents a Wooting keyboard.
/// </summary>
public sealed class WootingKeyboardRGBDevice : WootingRGBDevice, IKeyboard
{
    #region Properties & Fields

    IKeyboardDeviceInfo IKeyboard.DeviceInfo => (IKeyboardDeviceInfo)DeviceInfo;

    #endregion

    #region Constructors

    internal WootingKeyboardRGBDevice(WootingDeviceDescriptor descriptor, string deviceName, LedMapping<(int row, int column)> ledMapping, UpdateQueue<int> queue)
        : base(descriptor, new WootingKeyboardRGBDeviceInfo(descriptor, deviceName), ledMapping, queue)
    { }

    #endregion
}
