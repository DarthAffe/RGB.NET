using RGB.NET.Core;

namespace RGB.NET.Devices.Msi;

/// <inheritdoc cref="MsiRGBDevice" />
/// <summary>
/// Represents MSI VGA adapters.
/// </summary>
public sealed class MsiGraphicsCardRGBDevice : MsiRGBDevice, IGraphicsCard
{
    #region Constructors

    internal MsiGraphicsCardRGBDevice(MsiDeviceDescriptor descriptor, string deviceName, MsiUpdateQueue queue)
        : base(descriptor, deviceName, queue)
    { }

    #endregion
}
