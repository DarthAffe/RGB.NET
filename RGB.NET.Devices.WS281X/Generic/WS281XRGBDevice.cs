using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WS281X;

/// <inheritdoc cref="RGBDevice{WS281XRGBDeviceInfo,Int32}" />
/// <summary>
/// Represents a LED-stripe on a channel of a WS281X-controller.
/// </summary>
// ReSharper disable once InconsistentNaming
public sealed class WS281XRGBDevice : RGBDevice<WS281XRGBDeviceInfo, int>, ILedStripe
{
    #region Properties & Fields

    private readonly int _ledCount;

    /// <summary>
    /// Gets the controller the stripe is attached to.
    /// </summary>
    internal WS281XController Controller { get; }

    #endregion

    #region Constructors

    internal WS281XRGBDevice(WS281XDeviceDescriptor descriptor, string deviceName, UpdateQueue<int> queue)
        : base(descriptor.Id, new WS281XRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._ledCount = descriptor.LedCount;
        this.Controller = descriptor.Controller;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        for (int i = 0; i < _ledCount; i++)
            leds.Add(LedId.LedStripe1 + i, new Point(i * 10, 0), new Size(10, 10));
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key)
    {
        key = id - LedId.LedStripe1;
        return (key >= 0) && (key < _ledCount);
    }

    #endregion
}
