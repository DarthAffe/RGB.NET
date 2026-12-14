using System;
using System.Collections.Generic;
using HidSharp;

namespace RGB.NET.HID;

/// <summary>
/// Represents the list of connected HID-devices.
/// </summary>
/// <remarks>
/// The watchers use the devices of this machine, as reported by <see cref="DeviceList.Local"/>.
/// Implement it to test a provider with devices of your own, see <see cref="HidDeviceWatcherOptions{TData}.DeviceList"/>.
/// </remarks>
public interface IHidDeviceList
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
