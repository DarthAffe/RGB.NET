using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.CorsairLegacy;

/// <inheritdoc cref="RGBDevice{CorsairRGBDeviceInfo,CorsairLedId}" />
/// <inheritdoc cref="ICorsairRGBDevice" />
/// <summary>
/// Represents a CUE-device.
/// </summary>
public sealed class CorsairRGBDevice : RGBDevice<CorsairRGBDeviceInfo, CorsairLedId>, ICorsairRGBDevice
{
    #region Properties & Fields

    private readonly ImmutableArray<CorsairLedPosition> _leds;
    private readonly LedMapping<CorsairLedId> _ledMapping;

    #endregion

    #region Constructors

    internal CorsairRGBDevice(CorsairDeviceDescriptor descriptor, string deviceName, CorsairUpdateQueue queue)
        : base(descriptor.Id, CreateDeviceInfo(descriptor, deviceName), queue)
    {
        this._leds = descriptor.Leds;
        this._ledMapping = descriptor.LedMapping;
    }

    #endregion

    #region Methods

    // DIY-devices and the devices connected to their channels have the type of the controller
    private static CorsairRGBDeviceInfo CreateDeviceInfo(CorsairDeviceDescriptor descriptor, string deviceName)
        => descriptor.CorsairDeviceType switch
        {
            CorsairDeviceType.Keyboard => new CorsairKeyboardRGBDeviceInfo(descriptor, deviceName),
            CorsairDeviceType.Mouse => new CorsairMouseRGBDeviceInfo(descriptor, deviceName),
            _ => new CorsairRGBDeviceInfo(descriptor, deviceName)
        };

    /// <summary>
    /// Gets a value indicating whether the specified description has the same LEDs as this device, so the device can be rebound to it.
    /// </summary>
    /// <param name="descriptor">The description.</param>
    /// <returns><c>true</c> if the LEDs and the ids the SDK uses for them are the same; otherwise, <c>false</c>.</returns>
    internal bool HasSameLeds(CorsairDeviceDescriptor descriptor)
        => (descriptor.LedMapping.Count == _ledMapping.Count) && _ledMapping.All(x => descriptor.LedMapping.TryGetValue(x.ledId, out CorsairLedId id) && (id == x.mapping));

    /// <inheritdoc />
    /// <remarks>
    /// The LEDs are placed where the SDK reports them. Devices connected to a channel are moved to the top left, since their LEDs follow the ones of their controller.
    /// </remarks>
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        if (_leds.IsEmpty) return;

        float offsetX = DeviceInfo.LedOffset > 0 ? _leds.Min(x => x.Bounds.Location.X) : 0;
        float offsetY = DeviceInfo.LedOffset > 0 ? _leds.Min(x => x.Bounds.Location.Y) : 0;

        foreach (CorsairLedPosition position in _leds)
            if (_ledMapping.TryGetValue(position.Id, out LedId id) && (leds[id] == null))
                leds.Add(id, position.Bounds.Location.Translate(-offsetX, -offsetY), position.Bounds.Size);
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out CorsairLedId key) => _ledMapping.TryGetValue(id, out key);

    #endregion
}
