using System.Collections.Immutable;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.DynamicLighting;

/// <inheritdoc cref="RGBDevice{DynamicLightingRGBDeviceInfo,Int32}" />
/// <summary>
/// Represents a Dynamic Lighting device (a HID LampArray), controlled through the proxy.
/// </summary>
public sealed class DynamicLightingRGBDevice : RGBDevice<DynamicLightingRGBDeviceInfo, int>
{
    #region Properties & Fields

    private readonly ImmutableArray<DynamicLightingLed> _leds;
    private readonly LedMapping<int> _ledMapping;

    /// <summary>
    /// Gets the queue writing this device.
    /// </summary>
    internal DynamicLightingUpdateQueue DynamicLightingQueue => (DynamicLightingUpdateQueue)Queue;

    #endregion

    #region Constructors

    internal DynamicLightingRGBDevice(DynamicLightingDeviceDescriptor descriptor, string deviceName, DynamicLightingUpdateQueue queue)
        : base(descriptor.Id, new DynamicLightingRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._leds = descriptor.Leds;
        this._ledMapping = descriptor.LedMapping;
    }

    #endregion

    #region Methods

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
