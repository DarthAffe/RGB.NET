namespace RGB.NET.Devices.PlayStation;

/// <summary>
/// Contains a list of the connections a PlayStation controller can have.
/// </summary>
public enum PlayStationTransport
{
    /// <summary>
    /// The controller is connected by USB, or through the DualShock 4 wireless adapter.
    /// </summary>
    Usb,

    /// <summary>
    /// The controller is connected by bluetooth.
    /// </summary>
    Bluetooth
}
