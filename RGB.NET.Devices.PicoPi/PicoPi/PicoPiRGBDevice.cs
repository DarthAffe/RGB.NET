using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.PicoPi.Protocol;

namespace RGB.NET.Devices.PicoPi;

/// <inheritdoc cref="RGBDevice{PicoPiRGBDeviceInfo,Int32}" />
/// <summary>
/// Represents a channel of a device based on an Raspberry Pi Pico.
/// </summary>
public sealed class PicoPiRGBDevice : RGBDevice<PicoPiRGBDeviceInfo, int>
{
    #region Properties & Fields

    private readonly PicoPiUpdateQueue _queue;

    #endregion

    #region Constructors

    internal PicoPiRGBDevice(PicoPiDeviceDescriptor descriptor, string deviceName, PicoPiUpdateQueue queue)
        : base(descriptor.Id, new PicoPiRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._queue = queue;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    protected override void InitializeLeds(LedCollection.Builder leds) => StripeLeds.Add(leds, DeviceInfo.LedCount);

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => StripeLeds.TryGetIndex(id, DeviceInfo.LedCount, out key);

    /// <summary>
    /// Writes the device through the specified connection from now on.
    /// </summary>
    /// <param name="connection">The new connection to the Pico.</param>
    internal void Rebind(PicoPiConnection connection) => _queue.Rebind(connection);

    #endregion
}
