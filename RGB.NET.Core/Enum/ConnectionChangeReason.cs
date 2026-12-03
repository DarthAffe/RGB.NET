namespace RGB.NET.Core;

/// <summary>
/// Represents the reason the <see cref="DeviceConnectionState"/> of a device changed.
/// </summary>
public enum ConnectionChangeReason
{
    /// <summary>
    /// The device was found.
    /// </summary>
    Arrived,

    /// <summary>
    /// The device was unplugged or is no longer reported.
    /// </summary>
    Departed,

    /// <summary>
    /// Writing to the device failed too often in a row.
    /// </summary>
    WriteFailures,

    /// <summary>
    /// The session to the SDK or service was lost.
    /// </summary>
    SessionLost,

    /// <summary>
    /// The session to the SDK or service was restored.
    /// </summary>
    SessionRestored,

    /// <summary>
    /// The same hardware returned and the device uses it again.
    /// </summary>
    Rebound,

    /// <summary>
    /// The control over the device was handed to another application.
    /// </summary>
    ControlReleased,

    /// <summary>
    /// The control over the device was taken back.
    /// </summary>
    ControlResumed,

    /// <summary>
    /// The device was removed from its provider.
    /// </summary>
    Removed
}
