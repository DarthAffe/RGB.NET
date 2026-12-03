using System;
using System.Collections.Generic;
using HidSharp;

namespace RGB.NET.HID;

/// <summary>
/// Represents the list of connected HID-devices.
/// </summary>
/// <remarks>
/// It is the seam that lets tests replace <see cref="DeviceList.Local"/>.
/// </remarks>
internal interface IHidDeviceList
{
    /// <summary>
    /// Occurs when the list of connected devices changed.
    /// </summary>
    /// <remarks>
    /// It can be raised on any thread and more than once per change.
    /// </remarks>
    event EventHandler? Changed;

    /// <summary>
    /// Gets all connected HID-devices.
    /// </summary>
    /// <returns>The connected HID-devices.</returns>
    IEnumerable<HidDevice> GetHidDevices();
}
