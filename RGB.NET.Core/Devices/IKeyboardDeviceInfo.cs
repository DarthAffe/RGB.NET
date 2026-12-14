namespace RGB.NET.Core;

/// <inheritdoc />
/// <summary>
/// Represents the device information of a keyboard.
/// </summary>
/// <remarks>
/// Keyboards are found by their <see cref="IRGBDeviceInfo.DeviceType"/>, the device information tells their layout.
/// </remarks>
public interface IKeyboardDeviceInfo : IRGBDeviceInfo
{
    /// <summary>
    /// Gets the <see cref="KeyboardLayoutType"/> of the keyboard.
    /// </summary>
    KeyboardLayoutType Layout { get; }
}
