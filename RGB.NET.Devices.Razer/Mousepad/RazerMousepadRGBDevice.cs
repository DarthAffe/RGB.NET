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
    #region Properties & Fields

    private readonly LedMapping<int> _ledMapping;

    #endregion

    #region Constructors

    internal RazerMousepadRGBDevice(RazerDeviceDescriptor descriptor, string deviceName, RazerUpdateQueue queue)
        : base(descriptor, new RazerRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._ledMapping = descriptor.LedMapping;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds) => AddGrid(leds, _ledMapping, LedId.Mousepad1, 1, _Defines.MOUSEPAD_MAX_LEDS, 10);

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => TryGetGridIndex(_ledMapping, id, LedId.Mousepad1, _Defines.MOUSEPAD_MAX_LEDS, out key);

    #endregion
}
