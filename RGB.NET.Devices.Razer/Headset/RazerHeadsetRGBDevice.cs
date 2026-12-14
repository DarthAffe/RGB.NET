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
    #region Properties & Fields

    private readonly LedMapping<int> _ledMapping;

    #endregion

    #region Constructors

    internal RazerHeadsetRGBDevice(RazerDeviceDescriptor descriptor, string deviceName, RazerUpdateQueue queue)
        : base(descriptor, new RazerRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._ledMapping = descriptor.LedMapping;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds) => AddGrid(leds, _ledMapping, LedId.Headset1, 1, _Defines.HEADSET_MAX_LEDS, 10);

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => TryGetGridIndex(_ledMapping, id, LedId.Headset1, _Defines.HEADSET_MAX_LEDS, out key);

    #endregion
}
