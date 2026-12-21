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

    /// <summary>
    /// Gets the logical layout of the keyboard, the language of its key legends, or <c>null</c> if the device-provider cannot tell.
    /// </summary>
    /// <remarks>
    /// The names are the ones layouts use for the images of the legends:
    /// US (US international), NA (North America), EU, UK, BE, BR, CH, CN, DE, ES, FR, IT, ND (Nordic), RU, JP, KR, TW and MEX.
    /// The layout is read when the device is created, a change in the vendor software shows on the next device created for the keyboard.
    /// </remarks>
    string? LogicalLayout { get; }
}
