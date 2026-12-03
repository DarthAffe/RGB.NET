using System;
using System.Threading;

namespace RGB.NET.Core;

/// <summary>
/// Represents the options for watching devices arrive and depart.
/// </summary>
public sealed class DeviceWatchOptions
{
    #region Properties & Fields

    /// <summary>
    /// Gets or sets a bool indicating whether devices are watched after the start.
    /// If <c>false</c> the devices are enumerated once per session and again only to bring back a device disconnected by failed writes. Whether a failed or lost session is connected again is set by <see cref="RGBDeviceProviderOptions.SessionRetry"/>.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the interval devices are enumerated in by providers that are not notified about changes.
    /// </summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets or sets the interval devices are enumerated in by providers that are notified about changes, so a missed notification is caught up on.
    /// <see cref="Timeout.InfiniteTimeSpan"/> disables it.
    /// </summary>
    public TimeSpan FallbackPollInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets the time changes are collected before they are applied.
    /// </summary>
    public TimeSpan Debounce { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Gets or sets the time a disconnected device is kept before it is removed. By default disconnected devices are kept.
    /// </summary>
    public TimeSpan RemoveAfter { get; set; } = Timeout.InfiniteTimeSpan;

    /// <summary>
    /// Gets or sets the number of failed writes in a row after which a device is disconnected.
    /// </summary>
    public int FailuresUntilDisconnected { get; set; } = 3;

    #endregion

    #region Methods

    internal DeviceWatchOptions Clone() => (DeviceWatchOptions)MemberwiseClone();

    #endregion
}
