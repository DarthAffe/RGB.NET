using System;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.SteelSeries;

/// <inheritdoc cref="RGBDevice{SteelSeriesRGBDeviceInfo,SteelSeriesLedId}" />
/// <inheritdoc cref="ISteelSeriesRGBDevice" />
/// <summary>
/// Represents a SteelSeries-device. (keyboard, mouse, headset, mousepad).
/// </summary>
public sealed class SteelSeriesRGBDevice : RGBDevice<SteelSeriesRGBDeviceInfo, SteelSeriesLedId>, ISteelSeriesRGBDevice, IUnknownDevice//TODO DarthAffe 18.04.2020: It's know which kind of device this is, but they would need to be separated
{
    #region Properties & Fields

    private readonly LedMapping<SteelSeriesLedId> _ledMapping;

    #endregion

    #region Constructors

    internal SteelSeriesRGBDevice(SteelSeriesDeviceDescriptor descriptor, string deviceName, SteelSeriesUpdateQueue queue)
        : base(descriptor.Id, new SteelSeriesRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._ledMapping = descriptor.LedMapping;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        // a frozen mapping has no order, sorted the zones stay in order
        int position = 0;
        foreach (LedId id in _ledMapping.LedIds.Order())
            leds.Add(id, new Point(position++ * 10, 0), new Size(10, 10));
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out SteelSeriesLedId key) => _ledMapping.TryGetValue(id, out key) && Enum.IsDefined(key);

    #endregion
}
