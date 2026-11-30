using RGB.NET.Core;

namespace RGB.NET.Devices.CoolerMaster;

/// <inheritdoc cref="CoolerMasterRGBDevice" />
/// <summary>
/// Represents a CoolerMaster mouse.
/// </summary>
public sealed class CoolerMasterMouseRGBDevice : CoolerMasterRGBDevice, IMouse
{
    #region Constructors

    internal CoolerMasterMouseRGBDevice(CoolerMasterDeviceDescriptor descriptor, string deviceName, LedMapping<(int row, int column)> ledMapping, CoolerMasterUpdateQueue queue)
        : base(descriptor, new CoolerMasterMouseRGBDeviceInfo(descriptor, deviceName), ledMapping, queue)
    { }

    #endregion
}
