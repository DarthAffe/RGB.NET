using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Logitech;

/// <inheritdoc cref="RGBDevice{LogitechRGBDeviceInfo,Int32}" />
/// <inheritdoc cref="ILogitechRGBDevice" />
/// <summary>
/// Represents a generic Logitech-device. (keyboard, mouse, headset, mousepad).
/// </summary>
public abstract class LogitechRGBDevice : RGBDevice<LogitechRGBDeviceInfo, int>, ILogitechRGBDevice
{
    #region Constructors

    private protected LogitechRGBDevice(LogitechDeviceDescriptor descriptor, string deviceName, UpdateQueue<int> queue)
        : base(descriptor.Id, new LogitechRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
