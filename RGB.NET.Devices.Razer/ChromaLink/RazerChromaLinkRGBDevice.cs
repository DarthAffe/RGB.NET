// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;
using RGB.NET.Devices.Razer.Native;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RazerRGBDevice" />
/// <summary>
/// Represents a razer chroma link.
/// </summary>
public sealed class RazerChromaLinkRGBDevice : RazerRGBDevice
{
    #region Constructors

    internal RazerChromaLinkRGBDevice(RazerDeviceDescriptor descriptor, string deviceName, RazerUpdateQueue queue)
        : base(descriptor, new RazerRGBDeviceInfo(descriptor, deviceName), queue, new LedGrid(1, _Defines.CHROMALINK_MAX_LEDS, 10, LedId.Custom1))
    { }

    #endregion
}
