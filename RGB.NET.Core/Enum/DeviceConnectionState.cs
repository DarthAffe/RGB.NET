namespace RGB.NET.Core;

/// <summary>
/// Represents the connection state of a device.
/// </summary>
public enum DeviceConnectionState
{
    /// <summary>
    /// The device is connected and written on every update.
    /// </summary>
    Connected,

    /// <summary>
    /// The device is gone or failed, but it is kept with its LEDs.
    /// </summary>
    /// <remarks>
    /// It is used again if the same hardware returns.
    /// </remarks>
    Disconnected,

    /// <summary>
    /// The control over the device was handed to another application.
    /// </summary>
    /// <remarks>
    /// It keeps the latest frame and is written again on resume.
    /// </remarks>
    Suspended,

    /// <summary>
    /// The device was removed from its provider and will not be used again.
    /// </summary>
    Removed
}
