namespace RGB.NET.Devices.CoolerMaster;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a <see cref="CoolerMasterMouseRGBDevice" />.
/// </summary>
public sealed class CoolerMasterMouseRGBDeviceInfo : CoolerMasterRGBDeviceInfo
{
    #region Constructors

    /// <inheritdoc />
    /// <summary>
    /// Internal constructor of managed <see cref="CoolerMasterMouseRGBDeviceInfo" />.
    /// </summary>
    /// <param name="descriptor">The description of the mouse.</param>
    /// <param name="deviceName">The unique name of the mouse.</param>
    internal CoolerMasterMouseRGBDeviceInfo(CoolerMasterDeviceDescriptor descriptor, string deviceName)
        : base(descriptor, deviceName)
    { }

    #endregion
}
