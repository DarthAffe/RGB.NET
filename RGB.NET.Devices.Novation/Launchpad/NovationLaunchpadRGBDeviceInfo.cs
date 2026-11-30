namespace RGB.NET.Devices.Novation;

/// <inheritdoc />
/// <summary>
/// Represents a generic information for a <see cref="NovationLaunchpadRGBDevice" />.
/// </summary>
public sealed class NovationLaunchpadRGBDeviceInfo : NovationRGBDeviceInfo
{
    #region Constructors

    /// <inheritdoc />
    /// <summary>
    /// Internal constructor of managed <see cref="NovationLaunchpadRGBDeviceInfo" />.
    /// </summary>
    /// <param name="descriptor">The description of the device.</param>
    /// <param name="deviceName">The unique name of the device.</param>
    internal NovationLaunchpadRGBDeviceInfo(NovationDeviceDescriptor descriptor, string deviceName)
        : base(descriptor, deviceName)
    { }

    #endregion
}
