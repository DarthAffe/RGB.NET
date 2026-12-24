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
    /// </summary>
    /// <remarks>
    /// If <c>false</c> the devices are enumerated once per session and again only to bring back a device disconnected by failed writes.
    /// Whether a failed or lost session is connected again is set by <see cref="RGBDeviceProviderOptions.SessionRetry"/>.
    /// </remarks>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the interval devices are enumerated in by providers that are not notified about changes.
    /// </summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets or sets the interval devices are enumerated in by providers that are notified about changes.
    /// </summary>
    /// <remarks>
    /// It catches up on missed notifications.
    /// <see cref="Timeout.InfiniteTimeSpan"/> disables it.
    /// </remarks>
    public TimeSpan FallbackPollInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets or sets the time changes are collected before they are applied.
    /// </summary>
    public TimeSpan Debounce { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Gets or sets the time a disconnected device is kept before it is removed.
    /// </summary>
    /// <remarks>
    /// By default disconnected devices are kept.
    /// </remarks>
    public TimeSpan RemoveAfter { get; set; } = Timeout.InfiniteTimeSpan;

    /// <summary>
    /// Gets or sets the number of failed writes in a row after which a device is disconnected.
    /// </summary>
    /// <remarks>
    /// It is connected again as set by <see cref="ReconnectRetry"/>.
    /// </remarks>
    public int FailuresUntilDisconnected { get; set; } = 3;

    /// <summary>
    /// Gets or sets how a device whose writes failed, or that could not be connected again, is retried.
    /// </summary>
    /// <remarks>
    /// The delay grows with every failure in a row and starts over after a successful write, so a device that is present but cannot be written
    /// does not flap. Until the delay passed, the device is not connected again, even if it is reported.
    /// If disabled, it is only connected again after it departed and arrived again or the session reconnected.
    /// </remarks>
    public RetryOptions ReconnectRetry { get; set; } = new();

    #endregion

    #region Methods

    internal DeviceWatchOptions Clone()
    {
        DeviceWatchOptions clone = (DeviceWatchOptions)MemberwiseClone();
        clone.ReconnectRetry = ReconnectRetry?.Clone()!;
        return clone;
    }

    #endregion
}
