using RGB.NET.Core;

namespace RGB.NET.Devices.Msi;

/// <inheritdoc cref="MsiRGBDevice" />
/// <summary>
/// Represents a MSI mouse.
/// </summary>
public sealed class MsiMouseRGBDevice : MsiRGBDevice, IMouse
{
    #region Constructors

    internal MsiMouseRGBDevice(MsiDeviceDescriptor descriptor, string deviceName, MsiUpdateQueue queue)
        : base(descriptor, deviceName, queue)
    { }

    #endregion
}
