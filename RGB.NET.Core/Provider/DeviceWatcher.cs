using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace RGB.NET.Core.Provider;

/// <inheritdoc />
/// <summary>
/// Represents the base of a watcher.
/// </summary>
/// <remarks>
/// It handles the disposal and the cancellation of the enumerations.
/// </remarks>
/// <typeparam name="TDescriptor">The type of the device descriptor.</typeparam>
public abstract class DeviceWatcher<TDescriptor> : IDeviceWatcher<TDescriptor>
    where TDescriptor : DeviceDescriptor
{
    #region Properties & Fields

    private readonly CancellationTokenSource _disposeCts = new();
    private int _isDisposed;

    #endregion

    #region Methods

    /// <inheritdoc />
    public IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _isDisposed) != 0, this);

        return WatchLinkedAsync(cancellationToken);
    }

    private async IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchLinkedAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposeCts.Token);

        await foreach (DeviceEvent<TDescriptor> deviceEvent in WatchCoreAsync(cts.Token).ConfigureAwait(false))
            yield return deviceEvent;
    }

    /// <summary>
    /// Watches the devices.
    /// </summary>
    /// <remarks>
    /// See <see cref="IDeviceWatcher{TDescriptor}.WatchAsync"/> for the events to report.
    /// </remarks>
    /// <param name="cancellationToken">The token that is cancelled if the enumeration is cancelled or the watcher is disposed.</param>
    /// <returns>The reported events.</returns>
    protected abstract IAsyncEnumerable<DeviceEvent<TDescriptor>> WatchCoreAsync(CancellationToken cancellationToken);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) != 0) return;

        await _disposeCts.CancelAsync().ConfigureAwait(false);
        await OnDisposedAsync().ConfigureAwait(false);

        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Called once when the watcher is disposed, after the token of the running enumeration is cancelled.
    /// </summary>
    /// <returns>A task that represents the asynchronous operation.</returns>
    protected virtual ValueTask OnDisposedAsync() => ValueTask.CompletedTask;

    #endregion
}
