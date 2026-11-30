using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Wooting;

/// <inheritdoc cref="RGBDevice{WootingRGBDeviceInfo,Int32}" />
/// <inheritdoc cref="IWootingRGBDevice" />
/// <summary>
/// Represents a generic Wooting-device. (keyboard, keypad).
/// </summary>
public abstract class WootingRGBDevice : RGBDevice<WootingRGBDeviceInfo, int>, IWootingRGBDevice
{
    #region Constants

    private const float LED_SIZE = 19;

    #endregion

    #region Properties & Fields

    private readonly LedMapping<(int row, int column)> _ledMapping;

    /// <summary>
    /// Gets the queue writing this device.
    /// </summary>
    internal UpdateQueue<int> DeviceQueue => Queue;

    #endregion

    #region Constructors

    private protected WootingRGBDevice(WootingDeviceDescriptor descriptor, WootingRGBDeviceInfo info, LedMapping<(int row, int column)> ledMapping, UpdateQueue<int> queue)
        : base(descriptor.Id, info, queue)
    {
        this._ledMapping = ledMapping;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// Wooting reports no positions, so the LEDs are placed in the grid of the color matrix, row by row.
    /// </remarks>
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        foreach ((LedId ledId, (int row, int column)) in _ledMapping.OrderBy(x => x.mapping))
            leds.Add(ledId, new Point(column * LED_SIZE, row * LED_SIZE), new Size(LED_SIZE));
    }

    /// <inheritdoc />
    /// <remarks>
    /// The key is the index of the LED in the color matrix.
    /// </remarks>
    protected override bool TryResolveKey(LedId id, out int key)
    {
        key = _ledMapping.TryGetValue(id, out (int row, int column) position) ? WootingLedMappings.GetIndex(position.row, position.column) : -1;
        return key >= 0;
    }

    #endregion
}
