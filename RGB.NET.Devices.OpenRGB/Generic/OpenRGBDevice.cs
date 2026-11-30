using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.OpenRGB;

/// <inheritdoc cref="RGBDevice{OpenRGBDeviceInfo,Int32}" />
/// <summary>
/// Represents a controller of an OpenRGB server, or a zone or segment of it.
/// </summary>
public sealed class OpenRGBDevice : RGBDevice<OpenRGBDeviceInfo, int>, IOpenRGBDevice
{
    #region Properties & Fields

    private readonly ImmutableArray<OpenRGBLed> _leds;
    private readonly LedMapping<int> _ledMapping;

    #endregion

    #region Constructors

    internal OpenRGBDevice(OpenRGBDeviceDescriptor descriptor, string deviceName, OpenRGBUpdateQueue queue)
        : base(descriptor.Id, new OpenRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._leds = descriptor.Leds;
        this._ledMapping = descriptor.LedMapping;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets a value indicating whether the specified description has the same LEDs in the same order, so the device can be rebound to it.
    /// </summary>
    /// <param name="descriptor">The description.</param>
    /// <returns><c>true</c> if the LEDs are the same; otherwise, <c>false</c>.</returns>
    internal bool HasSameLeds(OpenRGBDeviceDescriptor descriptor)
        => (descriptor.LedMapping.Count == _ledMapping.Count) && _ledMapping.All(x => descriptor.LedMapping.TryGetValue(x.ledId, out int index) && (index == x.mapping));

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        foreach (OpenRGBLed led in _leds)
            leds.Add(led.Id, led.Location, led.Size);
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => _ledMapping.TryGetValue(id, out key);

    #endregion
}
