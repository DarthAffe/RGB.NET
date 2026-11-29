// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;
using RGB.NET.Devices.Razer.Native;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RazerRGBDevice" />
/// <summary>
/// Represents a razer mouse.
/// </summary>
public sealed class RazerMouseRGBDevice : RazerRGBDevice, IMouse
{
    #region Properties & Fields

    private readonly LedMapping<int> _ledMapping;

    #endregion

    #region Constructors

    internal RazerMouseRGBDevice(RazerDeviceDescriptor descriptor, string deviceName, RazerUpdateQueue queue)
        : base(descriptor, new RazerRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._ledMapping = descriptor.LedMapping;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        for (int row = 0; row < _Defines.MOUSE_MAX_ROW; row++)
            for (int column = 0; column < _Defines.MOUSE_MAX_COLUMN; column++)
                if (_ledMapping.TryGetValue((row * _Defines.MOUSE_MAX_COLUMN) + column, out LedId id))
                    leds.Add(id, new Point(column * 10, row * 10), new Size(10, 10));
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key)
        => _ledMapping.TryGetValue(id, out key) && (key >= 0) && (key < _Defines.MOUSE_MAX_LEDS);

    #endregion
}
