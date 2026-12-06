using System;

namespace RGB.NET.HID;

/// <summary>
/// Represents the options of a <see cref="DeviceChangeWatcher{TDescriptor}"/>.
/// </summary>
public sealed class DeviceChangeWatcherOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets the time the device list has to stay unchanged before a new snapshot is reported.
    /// </summary>
    public TimeSpan Debounce { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Gets the time provider used for the debounce and the fallback interval.
    /// </summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets the list of the connected HID-devices, its changes cause the snapshots.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> the HID-devices of this machine are used. Tests can use a list of their own.
    /// </remarks>
    public IHidDeviceList? DeviceList { get; init; }

    #endregion
}
