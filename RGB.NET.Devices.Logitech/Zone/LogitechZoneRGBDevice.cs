using RGB.NET.Core;

namespace RGB.NET.Devices.Logitech;

/// <inheritdoc cref="LogitechRGBDevice" />
/// <summary>
/// Represents a logitech zone-lightable device.
/// </summary>
public sealed class LogitechZoneRGBDevice : LogitechRGBDevice, IUnknownDevice //TODO DarthAffe 18.04.2020: It's know which kind of device this is, but they would need to be separated
{
    #region Properties & Fields

    private readonly LogitechZoneData _data;

    #endregion

    #region Constructors

    internal LogitechZoneRGBDevice(LogitechDeviceDescriptor descriptor, LogitechZoneData data, string deviceName, LogitechZoneUpdateQueue queue)
        : base(descriptor, deviceName, queue)
    {
        this._data = data;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        int position = 0;
        foreach (LedId id in _data.GetLedIds())
            leds.Add(id, new Point(position++ * 10, 0), new Size(10, 10));
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => _data.LedMapping.TryGetValue(id, out key) && _data.IsZone(key);

    #endregion
}
