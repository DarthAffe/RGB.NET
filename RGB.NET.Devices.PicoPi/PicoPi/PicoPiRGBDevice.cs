using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.PicoPi;

/// <inheritdoc cref="RGBDevice{PicoPiRGBDeviceInfo,Int32}" />
/// <summary>
/// Represents a channel of a device based on an Raspberry Pi Pico.
/// </summary>
public sealed class PicoPiRGBDevice : RGBDevice<PicoPiRGBDeviceInfo, int>
{
    #region Properties & Fields

    private readonly LedMapping<int> _ledMapping;
    private readonly PicoPiUpdateQueue _queue;

    #endregion

    #region Constructors

    internal PicoPiRGBDevice(PicoPiDeviceDescriptor descriptor, string deviceName, PicoPiUpdateQueue queue)
        : base(descriptor.Id, new PicoPiRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._ledMapping = descriptor.LedMapping;
        this._queue = queue;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        for (int i = 0; i < DeviceInfo.LedCount; i++)
            if (_ledMapping.TryGetValue(i, out LedId id))
                leds.Add(id, new Point(i * 10, 0), new Size(10, 10));
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => _ledMapping.TryGetValue(id, out key) && (key >= 0) && (key < DeviceInfo.LedCount);

    /// <summary>
    /// Writes the device through the specified connection from now on.
    /// </summary>
    /// <param name="connection">The new connection to the Pico.</param>
    internal void Rebind(PicoPiConnection connection) => _queue.Rebind(connection);

    #endregion
}
