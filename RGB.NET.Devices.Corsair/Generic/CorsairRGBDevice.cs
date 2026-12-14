using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Corsair;

/// <inheritdoc cref="RGBDevice{CorsairRGBDeviceInfo,CorsairLedId}" />
/// <summary>
/// Represents an iCUE-device.
/// </summary>
public sealed class CorsairRGBDevice : RGBDevice<CorsairRGBDeviceInfo, CorsairLedId>
{
    #region Constants

    private static readonly Size LED_SIZE = new(10, 10);

    #endregion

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

    private static CorsairRGBDeviceInfo CreateDeviceInfo(CorsairDeviceDescriptor descriptor, string deviceName)
        => descriptor.DeviceType == RGBDeviceType.Keyboard ? new CorsairKeyboardRGBDeviceInfo(descriptor, deviceName) : new CorsairRGBDeviceInfo(descriptor, deviceName);

    /// <inheritdoc />
    /// <remarks>
    /// The LEDs are placed where the SDK reports them. Devices connected to a channel are moved to the top left, since their LEDs follow the ones of their controller.
    /// </remarks>
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        if (_leds.IsEmpty) return;

        // Not by the led offset, the first device of a controller without own LEDs starts at 0
        bool isChannelDevice = DeviceInfo.ChannelDeviceType != null;
        float offsetX = isChannelDevice ? _leds.Min(x => x.X) : 0;
        float offsetY = isChannelDevice ? _leds.Min(x => x.Y) : 0;

        foreach (CorsairLedPosition position in _leds)
            if (_ledMapping.TryGetValue(position.Id, out LedId id) && (leds[id] == null))
                leds.Add(id, new Point(position.X - offsetX, position.Y - offsetY), LED_SIZE);
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out CorsairLedId key) => _ledMapping.TryGetValue(id, out key);

    #endregion
}
