using RGB.NET.Core;

namespace RGB.NET.Devices.Logitech;

/// <inheritdoc cref="LogitechRGBDevice" />
/// <summary>
/// Represents a logitech per-device-lightable device.
/// </summary>
public sealed class LogitechPerDeviceRGBDevice : LogitechRGBDevice
{
    #region Properties & Fields

    private readonly LedMapping<int> _ledMapping;

    #endregion

    #region Constructors

    internal LogitechPerDeviceRGBDevice(LogitechDeviceDescriptor descriptor, LogitechPerDeviceData data, string deviceName, LogitechPerDeviceUpdateQueue queue)
        : base(descriptor, deviceName, queue)
    {
        this._ledMapping = data.LedMapping;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        foreach ((LedId id, _) in _ledMapping)
            leds.Add(id, new Point(0, 0), new Size(10, 10));
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => _ledMapping.TryGetValue(id, out key);

    #endregion
}
