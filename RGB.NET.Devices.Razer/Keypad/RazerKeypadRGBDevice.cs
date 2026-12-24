// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;
using RGB.NET.Devices.Razer.Native;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RazerRGBDevice" />
/// <summary>
/// Represents a razer keypad.
/// </summary>
public sealed class RazerKeypadRGBDevice : RazerRGBDevice
{
    #region Constructors

    internal RazerKeypadRGBDevice(RazerDeviceDescriptor descriptor, string deviceName, RazerUpdateQueue queue)
        : base(descriptor, new RazerRGBDeviceInfo(descriptor, deviceName), queue, new LedGrid(_Defines.KEYPAD_MAX_ROW, _Defines.KEYPAD_MAX_COLUMN, 19, LedId.Keypad1))
    { }

    #endregion
}
