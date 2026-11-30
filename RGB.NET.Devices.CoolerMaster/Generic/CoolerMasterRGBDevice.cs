using System.Linq;
using RGB.NET.Core;
using RGB.NET.Core.Provider;
using RGB.NET.Devices.CoolerMaster.Native;

namespace RGB.NET.Devices.CoolerMaster;

/// <inheritdoc cref="RGBDevice{CoolerMasterRGBDeviceInfo,Int32}" />
/// <inheritdoc cref="ICoolerMasterRGBDevice" />
/// <summary>
/// Represents a CoolerMaster-device.
/// </summary>
public sealed class CoolerMasterRGBDevice : RGBDevice<CoolerMasterRGBDeviceInfo, int>, ICoolerMasterRGBDevice
{
    #region Constants

    private const float LED_SIZE = 19;

    #endregion

    #region Properties & Fields

    private readonly LedMapping<(int row, int column)> _ledMapping;

    #endregion

    #region Constructors

    internal CoolerMasterRGBDevice(CoolerMasterDeviceDescriptor descriptor, string deviceName, LedMapping<(int row, int column)> ledMapping, CoolerMasterUpdateQueue queue)
        : base(descriptor.Id, CreateDeviceInfo(descriptor, deviceName), queue)
    {
        this._ledMapping = ledMapping;
    }

    #endregion

    #region Methods

    // the SDK only knows keyboards and mice
    private static CoolerMasterRGBDeviceInfo CreateDeviceInfo(CoolerMasterDeviceDescriptor descriptor, string deviceName)
        => descriptor.DeviceType == RGBDeviceType.Keyboard ? new CoolerMasterKeyboardRGBDeviceInfo(descriptor, deviceName) : new CoolerMasterMouseRGBDeviceInfo(descriptor, deviceName);

    /// <inheritdoc />
    /// <remarks>
    /// The SDK reports no positions, so the LEDs are placed in the grid of the color matrix, row by row.
    /// </remarks>
    protected override void InitializeLeds(LedCollection.Builder leds)
    {
        foreach ((LedId ledId, (int row, int column)) in _ledMapping.OrderBy(x => x.mapping))
            leds.Add(ledId, new Point(column * LED_SIZE, row * LED_SIZE), new Size(LED_SIZE));
    }

    /// <inheritdoc />
    /// <remarks>
    /// The key is the index of the LED in the color matrix.
    /// </remarks>
    protected override bool TryResolveKey(LedId id, out int key)
    {
        key = _ledMapping.TryGetValue(id, out (int row, int column) position) ? _CoolerMasterColorMatrix.GetIndex(position.row, position.column) : -1;
        return key >= 0;
    }

    #endregion
}
