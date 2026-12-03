namespace RGB.NET.Devices.Logitech.HID;

/// <inheritdoc />
/// <summary>
/// Represents the data of a Lightspeed receiver that is not defined as a device itself. Only its wireless devices are reported.
/// </summary>
internal sealed record LogitechReceiverData : LogitechDeviceData
{
    #region Properties & Fields

    /// <summary>
    /// Gets the instance of the <see cref="LogitechReceiverData"/>.
    /// </summary>
    internal static LogitechReceiverData Instance { get; } = new();

    #endregion
}
