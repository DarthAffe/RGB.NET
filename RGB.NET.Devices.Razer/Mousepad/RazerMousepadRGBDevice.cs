// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;
using RGB.NET.Devices.Razer.Native;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RazerRGBDevice" />
/// <summary>
/// Represents a razer mousepad.
/// </summary>
public sealed class RazerMousepadRGBDevice : RazerRGBDevice
{
    #region Constructors

    internal RazerMousepadRGBDevice(RazerDeviceDescriptor descriptor, string deviceName, RazerUpdateQueue queue)
        : base(descriptor, new RazerRGBDeviceInfo(descriptor, deviceName), queue, new LedGrid(1, _Defines.MOUSEPAD_MAX_LEDS, 10, LedId.Mousepad1))
    { }

    #endregion
}
