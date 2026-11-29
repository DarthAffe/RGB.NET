// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;
using RGB.NET.Devices.Razer.Native;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RazerRGBDevice" />
/// <summary>
/// Represents a razer headset.
/// </summary>
public sealed class RazerHeadsetRGBDevice : RazerRGBDevice, IHeadset
{
    #region Constructors

    internal RazerHeadsetRGBDevice(RazerDeviceDescriptor descriptor, string deviceName, RazerUpdateQueue queue)
        : base(descriptor, new RazerRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        for (int i = 0; i < _Defines.HEADSET_MAX_LEDS; i++)
            leds.Add(LedId.Headset1 + i, new Point(i * 10, 0), new Size(10, 10));
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => TryGetIndex(id, LedId.Headset1, _Defines.HEADSET_MAX_LEDS, out key);

    #endregion
}
