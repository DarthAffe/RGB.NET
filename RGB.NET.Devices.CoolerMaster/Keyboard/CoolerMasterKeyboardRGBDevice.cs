using RGB.NET.Core;

namespace RGB.NET.Devices.CoolerMaster;

/// <inheritdoc cref="CoolerMasterRGBDevice" />
/// <summary>
/// Represents a CoolerMaster keyboard.
/// </summary>
public sealed class CoolerMasterKeyboardRGBDevice : CoolerMasterRGBDevice, IKeyboard
{
    #region Properties & Fields

    IKeyboardDeviceInfo IKeyboard.DeviceInfo => (IKeyboardDeviceInfo)DeviceInfo;

    #endregion

    #region Constructors

    internal CoolerMasterKeyboardRGBDevice(CoolerMasterDeviceDescriptor descriptor, string deviceName, LedMapping<(int row, int column)> ledMapping, CoolerMasterUpdateQueue queue)
        : base(descriptor, new CoolerMasterKeyboardRGBDeviceInfo(descriptor, deviceName), ledMapping, queue)
    { }

    #endregion
}
