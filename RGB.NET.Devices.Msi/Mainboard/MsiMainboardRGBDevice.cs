using RGB.NET.Core;

namespace RGB.NET.Devices.Msi;

/// <inheritdoc cref="MsiRGBDevice" />
/// <summary>
/// Represents a MSI mainboard.
/// </summary>
public sealed class MsiMainboardRGBDevice : MsiRGBDevice, IMainboard
{
    #region Constructors

    internal MsiMainboardRGBDevice(MsiDeviceDescriptor descriptor, string deviceName, MsiUpdateQueue queue)
        : base(descriptor, deviceName, queue)
    { }

    #endregion
}
