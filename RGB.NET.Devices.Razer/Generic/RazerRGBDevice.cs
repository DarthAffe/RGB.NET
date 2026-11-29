using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RGBDevice{RazerRGBDeviceInfo,Int32}" />
/// <inheritdoc cref="IRazerRGBDevice" />
/// <summary>
/// Represents a generic razer-device. (keyboard, mouse, headset, mousepad).
/// </summary>
public abstract class RazerRGBDevice : RGBDevice<RazerRGBDeviceInfo, int>, IRazerRGBDevice
{
    #region Constructors

    private protected RazerRGBDevice(RazerDeviceDescriptor descriptor, RazerRGBDeviceInfo info, RazerUpdateQueue queue)
        : base(descriptor.Id, info, queue)
    { }

    #endregion

    #region Methods

    /// <summary>
    /// Gets the index of the specified LED in a row of LEDs starting at <paramref name="first"/>.
    /// </summary>
    /// <param name="id">The id of the LED.</param>
    /// <param name="first">The id of the first LED.</param>
    /// <param name="count">The number of LEDs.</param>
    /// <param name="index">The index of the LED if it's part of the row.</param>
    /// <returns><c>true</c> if the LED is part of the row; otherwise, <c>false</c>.</returns>
    private protected static bool TryGetIndex(LedId id, LedId first, int count, out int index)
    {
        index = id - first;
        return (index >= 0) && (index < count);
    }

    #endregion
}
