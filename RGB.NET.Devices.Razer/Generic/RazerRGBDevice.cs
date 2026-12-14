using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RGBDevice{RazerRGBDeviceInfo,Int32}" />
/// <summary>
/// Represents a generic razer-device. (keyboard, mouse, headset, mousepad).
/// </summary>
public abstract class RazerRGBDevice : RGBDevice<RazerRGBDeviceInfo, int>
{
    #region Constructors

    private protected RazerRGBDevice(RazerDeviceDescriptor descriptor, RazerRGBDeviceInfo info, RazerUpdateQueue queue)
        : base(descriptor.Id, info, queue)
    { }

    #endregion

    #region Methods

    /// <summary>
    /// Adds the LEDs of an endpoint without a mapping of its own, like a mousepad or a headset.
    /// </summary>
    /// <remarks>
    /// An empty mapping adds every LED of the grid, numbered from <paramref name="first"/>. Otherwise only the mapped LEDs are added, at their place in the grid.
    /// </remarks>
    /// <param name="leds">The builder to add the LEDs to.</param>
    /// <param name="ledMapping">The mapping of the device.</param>
    /// <param name="first">The id of the first LED if the mapping is empty.</param>
    /// <param name="rows">The number of rows of the grid.</param>
    /// <param name="columns">The number of columns of the grid.</param>
    /// <param name="size">The size of a LED.</param>
    private protected static void AddGrid(LedCollection.Builder leds, LedMapping<int> ledMapping, LedId first, int rows, int columns, float size)
    {
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                int index = (row * columns) + column;

                LedId id;
                if (ledMapping.Count == 0)
                    id = first + index;
                else if (!ledMapping.TryGetValue(index, out id))
                    continue;

                leds.Add(id, new Point(column * size, row * size), new Size(size, size));
            }
    }

    /// <summary>
    /// Gets the index in the grid of the specified LED added by <see cref="AddGrid"/>.
    /// </summary>
    /// <param name="ledMapping">The mapping of the device.</param>
    /// <param name="id">The id of the LED.</param>
    /// <param name="first">The id of the first LED if the mapping is empty.</param>
    /// <param name="count">The number of LEDs of the grid.</param>
    /// <param name="index">The index of the LED if it is part of the grid.</param>
    /// <returns><c>true</c> if the LED is part of the grid; otherwise, <c>false</c>.</returns>
    private protected static bool TryGetGridIndex(LedMapping<int> ledMapping, LedId id, LedId first, int count, out int index)
    {
        if (ledMapping.Count > 0)
            return ledMapping.TryGetValue(id, out index) && (index >= 0) && (index < count);

        index = id - first;
        return (index >= 0) && (index < count);
    }

    #endregion
}
