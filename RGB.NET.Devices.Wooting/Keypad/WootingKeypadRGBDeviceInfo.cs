namespace RGB.NET.Devices.Wooting;

/// <summary>
/// Represents a generic information for a <see cref="WootingKeypadRGBDevice" />.
/// </summary>
public sealed class WootingKeypadRGBDeviceInfo : WootingRGBDeviceInfo
{
    #region Constructors

    /// <summary>
    /// Internal constructor of managed <see cref="WootingKeypadRGBDeviceInfo" />.
    /// </summary>
    /// <param name="descriptor">The description of the keypad.</param>
    /// <param name="deviceName">The unique name of the keypad.</param>
    internal WootingKeypadRGBDeviceInfo(WootingDeviceDescriptor descriptor, string deviceName)
        : base(descriptor, deviceName)
    { }

    #endregion
}
