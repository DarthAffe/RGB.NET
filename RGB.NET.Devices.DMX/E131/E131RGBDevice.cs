using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.DMX.E131;

/// <inheritdoc cref="RGBDevice{E131RGBDeviceInfo,Int32}" />
/// <summary>
/// Represents a device controlled through E1.31.
/// </summary>
public sealed class E131RGBDevice : RGBDevice<E131RGBDeviceInfo, int>, IUnknownDevice
{
    #region Properties & Fields

    private readonly ImmutableArray<E131Led> _leds;
    private readonly FrozenDictionary<LedId, int> _keys;

    #endregion

    #region Constructors

    internal E131RGBDevice(E131DeviceDescriptor descriptor, string deviceName, E131UpdateQueue queue)
        : base(descriptor.Id, new E131RGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._leds = descriptor.Leds;
        this._keys = _leds.Select((x, i) => (x.Id, i)).ToFrozenDictionary(x => x.Id, x => x.i);
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        for (int i = 0; i < _leds.Length; i++)
            leds.Add(_leds[i].Id, new Point(i * 10, 0), new Size(10, 10));
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => _keys.TryGetValue(id, out key);

    #endregion
}
