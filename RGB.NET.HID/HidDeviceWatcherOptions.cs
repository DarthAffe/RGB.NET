using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace RGB.NET.HID;

/// <summary>
/// Represents the options of a <see cref="HidDeviceWatcher{TDescriptor,TData}"/>.
/// </summary>
/// <typeparam name="TData">The type of the provider-specific data of the definitions.</typeparam>
public sealed class HidDeviceWatcherOptions<TData>
{
    #region Properties & Fields

    /// <summary>
    /// Gets the time the device list has to stay unchanged before a new snapshot is reported.
    /// </summary>
    public TimeSpan Debounce { get; init; } = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// Gets the time provider used for the debounce and the retries.
    /// </summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets the logger used to report devices that cannot be described and the detected and undefined devices.
    /// </summary>
    public ILogger Logger { get; init; } = NullLogger.Instance;

    /// <summary>
    /// Gets the detection of devices that are not defined.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> only defined devices are reported.
    /// </remarks>
    public HidDeviceDetection<TData>? Detection { get; init; }

    /// <summary>
    /// Gets the time after which devices that could not be described or detected are tried again, if the device list does not change before.
    /// </summary>
    /// <remarks>
    /// While they keep failing every retry waits twice as long as the one before, up to five minutes or this interval if it is longer.
    /// A change of the device list starts over with this interval.
    /// <see cref="Timeout.InfiniteTimeSpan"/> only tries them again after the next change.
    /// </remarks>
    public TimeSpan DescribeRetryInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Gets the list of the connected HID-devices.
    /// </summary>
    /// <remarks>
    /// If <c>null</c> the HID-devices of this machine are used. Tests can use a list of their own.
    /// </remarks>
    public IHidDeviceList? DeviceList { get; init; }

    /// <summary>
    /// Gets the vendor ids of which devices that are neither defined nor detected are logged.
    /// </summary>
    /// <remarks>
    /// Every device is logged once with its vendor and product id, so it can be added to the definitions.
    /// </remarks>
    public IReadOnlyCollection<int> UndefinedVendorIds { get; init; } = [];

    #endregion
}
