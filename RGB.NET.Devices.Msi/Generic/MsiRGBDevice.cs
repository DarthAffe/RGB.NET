using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Msi;

/// <inheritdoc cref="RGBDevice{MsiRGBDeviceInfo,Int32}" />
/// <summary>
/// Represents an MSI-device.
/// </summary>
public sealed class MsiRGBDevice : RGBDevice<MsiRGBDeviceInfo, int>
{
    #region Properties & Fields

    private readonly MsiDeviceDescriptor _descriptor;

    #endregion

    #region Constructors

    internal MsiRGBDevice(MsiDeviceDescriptor descriptor, string deviceName, MsiUpdateQueue queue)
        : base(descriptor.Id, new MsiRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._descriptor = descriptor;
    }

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// The SDK reports no positions, so the LEDs are placed in a row.
    /// </remarks>
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        Size ledSize = _descriptor.LedSize;
        for (int i = 0; i < _descriptor.LedCount; i++)
            leds.Add(_descriptor.FirstLed + i, new Point(i * ledSize.Width, 0), ledSize);
    }

    /// <inheritdoc />
    protected override bool TryResolveKey(LedId id, out int key) => _descriptor.TryGetIndex(id, out key);

    #endregion
}
