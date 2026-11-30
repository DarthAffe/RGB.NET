using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Wooting;

/// <inheritdoc cref="WootingRGBDevice" />
/// <summary>
/// Represents a Wooting keypad.
/// </summary>
public sealed class WootingKeypadRGBDevice : WootingRGBDevice, IKeypad
{
    #region Constructors

    internal WootingKeypadRGBDevice(WootingDeviceDescriptor descriptor, string deviceName, LedMapping<(int row, int column)> ledMapping, UpdateQueue<int> queue)
        : base(descriptor, new WootingKeypadRGBDeviceInfo(descriptor, deviceName), ledMapping, queue)
    { }

    #endregion
}
