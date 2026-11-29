using RGB.NET.Core;

namespace RGB.NET.Devices.Logitech;

/// <inheritdoc cref="LogitechRGBDevice" />
/// <summary>
/// Represents a logitech per-key-lightable device.
/// </summary>
public sealed class LogitechPerKeyRGBDevice : LogitechRGBDevice, IUnknownDevice //TODO DarthAffe 18.04.2020: It's know which kind of device this is, but they would need to be separated
{
    #region Properties & Fields

    private readonly LedMapping<LogitechLedId> _ledMapping;

    #endregion

    #region Constructors

    internal LogitechPerKeyRGBDevice(LogitechDeviceDescriptor descriptor, LogitechPerKeyData data, string deviceName, LogitechPerKeyUpdateQueue queue)
        : base(descriptor, deviceName, queue)
    {
        this._ledMapping = data.LedMapping;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        int position = 0;
        foreach ((LedId id, _) in _ledMapping)
            leds.Add(id, new Point(position++ * 19, 0), new Size(19, 19));
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key)
    {
        bool isMapped = _ledMapping.TryGetValue(id, out LogitechLedId keyName);
        key = (int)keyName;
        return isMapped;
    }

    #endregion
}
