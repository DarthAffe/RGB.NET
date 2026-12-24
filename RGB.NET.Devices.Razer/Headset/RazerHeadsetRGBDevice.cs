// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;
using RGB.NET.Devices.Razer.Native;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RazerRGBDevice" />
/// <summary>
/// Represents a razer headset.
/// </summary>
public sealed class RazerHeadsetRGBDevice : RazerRGBDevice
{
    #region Constructors

    internal RazerHeadsetRGBDevice(RazerDeviceDescriptor descriptor, string deviceName, RazerUpdateQueue queue)
        : base(descriptor, new RazerRGBDeviceInfo(descriptor, deviceName), queue, new LedGrid(1, _Defines.HEADSET_MAX_LEDS, 10, LedId.Headset1))
    { }

    #endregion
}
