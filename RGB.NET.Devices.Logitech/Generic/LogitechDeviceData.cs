namespace RGB.NET.Devices.Logitech;

/// <summary>
/// Represents the Logitech-specific data of a <see cref="RGB.NET.HID.HidDeviceDefinition{TData}"/>. It tells the provider how the SDK drives the device.
/// </summary>
/// <remarks>
/// The SDK cannot address single devices, it drives every device of a kind at once.
/// See <see cref="LogitechPerKeyData"/>, <see cref="LogitechZoneData"/> and <see cref="LogitechPerDeviceData"/>.
/// </remarks>
public abstract record LogitechDeviceData
{
    #region Constructors

    private protected LogitechDeviceData() { }

    #endregion
}
