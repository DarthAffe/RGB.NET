using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Razer;

/// <inheritdoc cref="RGBDevice{RazerRGBDeviceInfo,Int32}" />
/// <summary>
/// Represents a generic razer-device. (keyboard, mouse, headset, mousepad).
/// </summary>
public abstract class RazerRGBDevice : RGBDevice<RazerRGBDeviceInfo, int>
{
    #region Properties & Fields

    private readonly LedMapping<int> _ledMapping;
    private readonly LedGrid _grid;

    #endregion

    #region Constructors

    private protected RazerRGBDevice(RazerDeviceDescriptor descriptor, RazerRGBDeviceInfo info, RazerUpdateQueue queue, LedGrid grid)
        : base(descriptor.Id, info, queue)
    {
        this._ledMapping = descriptor.LedMapping;
        this._grid = grid;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// The mapped LEDs are added at their place in the grid of the endpoint. If the mapping is empty, every LED of the grid is added on endpoints that number them.
    /// </remarks>
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        for (int row = 0; row < _grid.Rows; row++)
            for (int column = 0; column < _grid.Columns; column++)
                if (TryGetLedId((row * _grid.Columns) + column, out LedId id))
                    leds.Add(id, new Point(column * _grid.LedSize, row * _grid.LedSize), new Size(_grid.LedSize));
    }

    private bool TryGetLedId(int index, out LedId id)
    {
        if ((_ledMapping.Count > 0) || (_grid.FirstLed == null)) return _ledMapping.TryGetValue(index, out id);

        id = _grid.FirstLed.Value + index;
        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The key is the index of the LED in the grid.
    /// </remarks>
    protected override bool TryResolveKey(LedId id, out int key)
    {
        if ((_ledMapping.Count == 0) && (_grid.FirstLed != null))
            key = id - _grid.FirstLed.Value;
        else if (!_ledMapping.TryGetValue(id, out key))
            return false;

        return (key >= 0) && (key < (_grid.Rows * _grid.Columns));
    }

    #endregion

    /// <summary>
    /// Represents the LEDs of an endpoint.
    /// </summary>
    /// <param name="Rows">The number of rows.</param>
    /// <param name="Columns">The number of columns.</param>
    /// <param name="LedSize">The width and height of a LED.</param>
    /// <param name="FirstLed">The id the LEDs are numbered from if the mapping of the device is empty, <c>null</c> if the endpoint needs a mapping.</param>
    private protected sealed record LedGrid(int Rows, int Columns, float LedSize, LedId? FirstLed = null);
}
