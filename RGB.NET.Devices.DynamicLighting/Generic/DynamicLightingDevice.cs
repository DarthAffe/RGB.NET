using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.DynamicLighting;

/// <inheritdoc cref="RGBDevice{DynamicLightingDeviceInfo,Int32}" />
/// <summary>
/// Represents a Dynamic Lighting device (a HID LampArray), controlled through the proxy.
/// </summary>
public sealed class DynamicLightingDevice : RGBDevice<DynamicLightingDeviceInfo, int>, IDynamicLightingDevice
{
    #region Properties & Fields

    private readonly ImmutableArray<DynamicLightingLed> _leds;
    private readonly LedMapping<int> _ledMapping;

    #endregion

    #region Constructors

    internal DynamicLightingDevice(DynamicLightingDeviceDescriptor descriptor, string deviceName, DynamicLightingUpdateQueue queue)
        : base(descriptor.Id, new DynamicLightingDeviceInfo(descriptor, deviceName), queue)
    {
        this._leds = descriptor.Leds;
        this._ledMapping = descriptor.LedMapping;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets a value indicating whether the specified description has the same LEDs on the same lamps, so the device can be rebound to it.
    /// </summary>
    /// <param name="descriptor">The description.</param>
    /// <returns><c>true</c> if the LEDs are the same; otherwise, <c>false</c>.</returns>
    internal bool HasSameLeds(DynamicLightingDeviceDescriptor descriptor)
        => (descriptor.LedMapping.Count == _ledMapping.Count) && _ledMapping.All(x => descriptor.LedMapping.TryGetValue(x.ledId, out int index) && (index == x.mapping));

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        foreach (DynamicLightingLed led in _leds)
            leds.Add(led.Id, led.Location, led.Size);
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => _ledMapping.TryGetValue(id, out key);

    #endregion
}
