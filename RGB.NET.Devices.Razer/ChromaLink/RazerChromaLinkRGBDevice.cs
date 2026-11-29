// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;
using RGB.NET.Devices.Razer.Native;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RazerRGBDevice" />
/// <summary>
/// Represents a razer chroma link.
/// </summary>
public sealed class RazerChromaLinkRGBDevice : RazerRGBDevice, IUnknownDevice
{
    #region Constructors

    internal RazerChromaLinkRGBDevice(RazerDeviceDescriptor descriptor, string deviceName, RazerUpdateQueue queue)
        : base(descriptor, new RazerRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        for (int i = 0; i < _Defines.CHROMALINK_MAX_LEDS; i++)
            leds.Add(LedId.Custom1 + i, new Point(i * 10, 0), new Size(10, 10));
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => TryGetIndex(id, LedId.Custom1, _Defines.CHROMALINK_MAX_LEDS, out key);

    #endregion
}
