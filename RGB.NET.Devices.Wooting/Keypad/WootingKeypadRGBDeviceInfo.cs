namespace RGB.NET.Devices.Wooting;

/// <inheritdoc />
/// <summary>
/// Represents the device information of a Wooting keypad.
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
