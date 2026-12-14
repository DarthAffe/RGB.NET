using System;
using System.Collections.Generic;
using System.Threading;

namespace RGB.NET.Core.Provider;

/// <summary>
/// Represents a watcher reporting the devices of a provider and the changes to them.
/// </summary>
/// <remarks>
/// Watchers only report, the provider applies the changes.
/// </remarks>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
public interface IDeviceWatcher<TDescriptor> : IAsyncDisposable
    where TDescriptor : DeviceDescriptor
{
    /// <summary>
    /// Watches the devices.
    /// </summary>
    /// <remarks>
    /// The first event of every enumeration is a <see cref="DeviceEvent{TDescriptor}.Snapshot"/> of everything present, so enumerating again gives a fresh state.
    /// Only one enumeration runs at a time. It completes if there will not be any further changes and ends with an <see cref="OperationCanceledException"/> if it is cancelled or the watcher is disposed.
    /// </remarks>
    /// <param name="cancellationToken">The token to stop watching.</param>
    /// <returns>The reported events.</returns>
    /// <exception cref="ObjectDisposedException">The watcher is disposed.</exception>
    IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchAsync(CancellationToken cancellationToken);
}
