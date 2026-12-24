using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.CorsairLegacy;

/// <inheritdoc cref="RGBDevice{CorsairRGBDeviceInfo,CorsairLedId}" />
/// <summary>
/// Represents a CUE-device.
/// </summary>
public sealed class CorsairRGBDevice : RGBDevice<CorsairRGBDeviceInfo, CorsairLedId>
{
    #region Properties & Fields

    private readonly ImmutableArray<CorsairLedPosition> _leds;
    private readonly LedMapping<CorsairLedId> _ledMapping;

    /// <summary>
    /// Gets the queue writing this device.
    /// </summary>
    internal CorsairUpdateQueue DeviceQueue => (CorsairUpdateQueue)Queue;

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

    private static CorsairRGBDeviceInfo CreateDeviceInfo(CorsairDeviceDescriptor descriptor, string deviceName)
        => descriptor.CorsairDeviceType switch
        {
            CorsairDeviceType.Keyboard => new CorsairKeyboardRGBDeviceInfo(descriptor, deviceName),
            CorsairDeviceType.Mouse => new CorsairMouseRGBDeviceInfo(descriptor, deviceName),
            _ => new CorsairRGBDeviceInfo(descriptor, deviceName)
        };

    /// <inheritdoc />
    /// <remarks>
    /// The LEDs are placed where the SDK reports them. Devices connected to a channel are moved to the top left, since their LEDs follow the ones of their controller.
    /// </remarks>
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        if (_leds.IsEmpty) return;

        // Not by the led offset, the first device of a controller without own LEDs starts at 0
        bool isChannelDevice = DeviceInfo.ChannelDeviceType != null;
        float offsetX = isChannelDevice ? _leds.Min(x => x.Bounds.Location.X) : 0;
        float offsetY = isChannelDevice ? _leds.Min(x => x.Bounds.Location.Y) : 0;

        foreach (CorsairLedPosition position in _leds)
            if (_ledMapping.TryGetValue(position.Id, out LedId id) && (leds[id] == null))
                leds.Add(id, position.Bounds.Location.Translate(-offsetX, -offsetY), position.Bounds.Size);
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out CorsairLedId key) => _ledMapping.TryGetValue(id, out key);

    #endregion
}
