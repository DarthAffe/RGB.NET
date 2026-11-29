// ReSharper disable MemberCanBePrivate.Global
// ReSharper disable UnusedMember.Global

using RGB.NET.Core;
using RGB.NET.Devices.Razer.Native;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RazerRGBDevice" />
/// <summary>
/// Represents a razer keypad.
/// </summary>
public sealed class RazerKeypadRGBDevice : RazerRGBDevice, IKeypad
{
    #region Constructors

    internal RazerKeypadRGBDevice(RazerDeviceDescriptor descriptor, string deviceName, RazerUpdateQueue queue)
        : base(descriptor, new RazerRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        for (int row = 0; row < _Defines.KEYPAD_MAX_ROW; row++)
            for (int column = 0; column < _Defines.KEYPAD_MAX_COLUMN; column++)
                leds.Add(LedId.Keypad1 + ((row * _Defines.KEYPAD_MAX_COLUMN) + column), new Point(column * 19, row * 19), new Size(19, 19));
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => TryGetIndex(id, LedId.Keypad1, _Defines.KEYPAD_MAX_LEDS, out key);

    #endregion
}
