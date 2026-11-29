// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;
using RGB.NET.Devices.Razer.Native;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RazerRGBDevice" />
/// <summary>
/// Represents a razer keyboard.
/// </summary>
public sealed class RazerKeyboardRGBDevice : RazerRGBDevice, IKeyboard
{
    #region Properties & Fields

    IKeyboardDeviceInfo IKeyboard.DeviceInfo => (IKeyboardDeviceInfo)DeviceInfo;

    private readonly LedMapping<int> _ledMapping;

    #endregion

    #region Constructors

    internal RazerKeyboardRGBDevice(RazerDeviceDescriptor descriptor, string deviceName, RazerUpdateQueue queue)
        : base(descriptor, new RazerKeyboardRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._ledMapping = descriptor.LedMapping;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        for (int row = 0; row < _Defines.KEYBOARD_MAX_ROW; row++)
            for (int column = 0; column < _Defines.KEYBOARD_MAX_COLUMN; column++)
                if (_ledMapping.TryGetValue((row * _Defines.KEYBOARD_MAX_COLUMN) + column, out LedId id))
                    leds.Add(id, new Point(column * 19, row * 19), new Size(19, 19));
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key)
        => _ledMapping.TryGetValue(id, out key) && (key >= 0) && (key < _Defines.KEYBOARD_MAX_LEDS);

    #endregion
}
