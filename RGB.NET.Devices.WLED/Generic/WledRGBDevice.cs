using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.WLED;

/// <inheritdoc cref="RGBDevice{WledRGBDeviceInfo,Int32}" />
/// <inheritdoc cref="IWledRGBDevice" />
/// <summary>
/// Represents a WLED-device.
/// </summary>
public sealed class WledRGBDevice : RGBDevice<WledRGBDeviceInfo, int>, IWledRGBDevice, ILedStripe
{
    #region Properties & Fields

    private readonly int _ledCount;

    #endregion

    #region Constructors

    internal WledRGBDevice(WledDeviceDescriptor descriptor, string deviceName, WledUpdateQueue queue)
        : base(descriptor.Id, new WledRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._ledCount = descriptor.LedCount;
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
