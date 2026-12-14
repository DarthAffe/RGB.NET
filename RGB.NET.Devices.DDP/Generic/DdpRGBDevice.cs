using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.DDP;

/// <inheritdoc cref="RGBDevice{DdpRGBDeviceInfo,Int32}" />
/// <summary>
/// Represents a device controlled through DDP.
/// </summary>
public sealed class DdpRGBDevice : RGBDevice<DdpRGBDeviceInfo, int>
{
    #region Properties & Fields

    private readonly int _ledCount;

    #endregion

    #region Constructors

    internal DdpRGBDevice(DdpDeviceDescriptor descriptor, string deviceName, DdpUpdateQueue queue)
        : base(descriptor.Id, new DdpRGBDeviceInfo(descriptor, deviceName), queue)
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
