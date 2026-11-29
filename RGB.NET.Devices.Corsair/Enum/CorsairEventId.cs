// ReSharper disable InconsistentNaming
// ReSharper disable UnusedMember.Global

namespace RGB.NET.Devices.Corsair;

/// <summary>
/// iCUE-SDK: contains a list of event identifiers
/// </summary>
internal enum CorsairEventId
{
    /// <summary>
    /// iCUE-SDK: invalid event
    /// </summary>
    Invalid = 0,

    /// <summary>
    /// iCUE-SDK: a device was connected or disconnected
    /// </summary>
    DeviceConnectionStatusChangedEvent = 1,

    /// <summary>
    /// iCUE-SDK: a macro key was pressed or released
    /// </summary>
    KeyEvent = 2
}
