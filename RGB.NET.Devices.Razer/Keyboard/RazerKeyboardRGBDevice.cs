// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Devices.Razer.Native;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RazerRGBDevice" />
/// <summary>
/// Represents a razer keyboard.
/// </summary>
public sealed class RazerKeyboardRGBDevice : RazerRGBDevice
{
    #region Constructors

    internal RazerKeyboardRGBDevice(RazerDeviceDescriptor descriptor, string deviceName, RazerUpdateQueue queue)
        : base(descriptor, new RazerKeyboardRGBDeviceInfo(descriptor, deviceName), queue, new LedGrid(_Defines.KEYBOARD_MAX_ROW, _Defines.KEYBOARD_MAX_COLUMN, 19))
    { }

    #endregion
}
