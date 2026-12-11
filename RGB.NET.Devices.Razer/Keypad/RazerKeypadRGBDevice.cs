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
    #region Properties & Fields

    private readonly LedMapping<int> _ledMapping;

    #endregion

    #region Constructors

    internal RazerKeypadRGBDevice(RazerDeviceDescriptor descriptor, string deviceName, RazerUpdateQueue queue)
        : base(descriptor, new RazerRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._ledMapping = descriptor.LedMapping;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds) => AddGrid(leds, _ledMapping, LedId.Keypad1, _Defines.KEYPAD_MAX_ROW, _Defines.KEYPAD_MAX_COLUMN, 19);

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => TryGetGridIndex(_ledMapping, id, LedId.Keypad1, _Defines.KEYPAD_MAX_LEDS, out key);

    #endregion
}
