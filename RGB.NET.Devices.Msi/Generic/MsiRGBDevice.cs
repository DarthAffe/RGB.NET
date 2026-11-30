using RGB.NET.Core;
using RGB.NET.Core.Provider;

namespace RGB.NET.Devices.Msi;

/// <inheritdoc cref="RGBDevice{MsiRGBDeviceInfo,Int32}" />
/// <inheritdoc cref="IMsiRGBDevice" />
/// <summary>
/// Represents a generic MSI-device. (mainboard, graphics card, mouse).
/// </summary>
public abstract class MsiRGBDevice : RGBDevice<MsiRGBDeviceInfo, int>, IMsiRGBDevice
{
    #region Properties & Fields

    private readonly MsiDeviceDescriptor _descriptor;

    #endregion

    #region Constructors

    private protected MsiRGBDevice(MsiDeviceDescriptor descriptor, string deviceName, MsiUpdateQueue queue)
        : base(descriptor.Id, new MsiRGBDeviceInfo(descriptor, deviceName), queue)
    {
        this._descriptor = descriptor;
    }

    #endregion

    #region Methods

    /// <summary>
    /// Gets a value indicating whether the specified description has the same LEDs as this device, so the device can be rebound to it.
    /// </summary>
    /// <param name="descriptor">The description.</param>
    /// <returns><c>true</c> if it's the same SDK type with the same number of LEDs; otherwise, <c>false</c>.</returns>
    internal bool HasSameLeds(MsiDeviceDescriptor descriptor)
        => (descriptor.MsiDeviceType == _descriptor.MsiDeviceType) && (descriptor.LedCount == _descriptor.LedCount);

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
