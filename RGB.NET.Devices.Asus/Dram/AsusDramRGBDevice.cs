using RGB.NET.Core;

namespace RGB.NET.Devices.Asus;

/// <inheritdoc cref="AsusRGBDevice" />
/// <summary>
/// Represents an Asus DRAM.
/// </summary>
public sealed class AsusDramRGBDevice : AsusRGBDevice, IDRAM
{
    #region Constructors

    internal AsusDramRGBDevice(AsusDeviceDescriptor descriptor, string deviceName, AsusUpdateQueue queue)
        : base(descriptor, new AsusRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
