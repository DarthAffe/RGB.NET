using RGB.NET.Core;

namespace RGB.NET.Devices.Asus;

/// <inheritdoc cref="AsusRGBDevice" />
/// <summary>
/// Represents an Asus graphics card.
/// </summary>
public sealed class AsusGraphicsCardRGBDevice : AsusRGBDevice, IGraphicsCard
{
    #region Constructors

    internal AsusGraphicsCardRGBDevice(AsusDeviceDescriptor descriptor, string deviceName, AsusUpdateQueue queue)
        : base(descriptor, new AsusRGBDeviceInfo(descriptor, deviceName), queue)
    { }

    #endregion
}
