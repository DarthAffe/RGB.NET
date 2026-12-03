using System.Collections.Immutable;
using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Asus;

/// <inheritdoc cref="RGBDevice{AsusRGBDeviceInfo,AsusLedKey}" />
/// <summary>
/// Represents an Asus-device.
/// </summary>
public sealed class AsusRGBDevice : RGBDevice<AsusRGBDeviceInfo, AsusLedKey>
{
    #region Properties & Fields

    private readonly ImmutableArray<(LedId id, AsusLedKey key)> _leds;
    private readonly LedMapping<AsusLedKey> _ledMapping;
    private readonly Size _ledSize;

    #endregion

    #region Constructors

    internal AsusRGBDevice(AsusDeviceDescriptor descriptor, string deviceName, AsusUpdateQueue queue)
        : base(descriptor.Id, CreateDeviceInfo(descriptor, deviceName), queue)
    {
        this._leds = descriptor.Leds;
        this._ledMapping = descriptor.LedMapping;
        this._ledSize = descriptor.LedSize;
    }

    #endregion

    #region Methods

    private static AsusRGBDeviceInfo CreateDeviceInfo(AsusDeviceDescriptor descriptor, string deviceName)
        => descriptor.DeviceType == RGBDeviceType.Keyboard ? new AsusKeyboardRGBDeviceInfo(descriptor, deviceName) : new AsusRGBDeviceInfo(descriptor, deviceName);

    /// <summary>
    /// Lets this device write to the SDK-device of the specified description.
    /// </summary>
    /// <remarks>
    /// Only possible if it is the same kind of device with the same LEDs.
    /// </remarks>
    /// <param name="descriptor">The description of the device.</param>
    /// <returns><c>true</c> if the device writes to the new SDK-device; otherwise, <c>false</c>.</returns>
    internal bool TryRebind(AsusDeviceDescriptor descriptor)
    {
        if ((DeviceInfo.AsusDeviceType != descriptor.AsusDeviceType)
         || (DeviceInfo.Model != descriptor.Model)
         || !_leds.SequenceEqual(descriptor.Leds))
            return false;

        ((AsusUpdateQueue)Queue).Bind(descriptor);
        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    /// The SDK reports no positions, so the LEDs are placed in a row.
    /// </remarks>
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        for (int i = 0; i < _leds.Length; i++)
            leds.Add(_leds[i].id, new Point(i * _ledSize.Width, 0), _ledSize);
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out AsusLedKey key) => _ledMapping.TryGetValue(id, out key);

    #endregion
}
